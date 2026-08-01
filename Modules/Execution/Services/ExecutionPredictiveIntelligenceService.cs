using Microsoft.Extensions.Options;
using System.Text.RegularExpressions;
//using SmartHouse.Modules.Execution.Intelligence.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Execution.Constants;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ExecutionPredictiveIntelligenceService : IExecutionPredictiveIntelligenceService
{
    private readonly IExecutionIntelligenceRepository _repository;
    private readonly ITaskFeatureEngineeringService _features;
    private readonly IConfigurableTaskRiskScoringEngine _scoring;
    private readonly IIntelligenceRecommendationEngine _recommendations;
    private readonly IExecutionModelRegistryService _models;
    private readonly IExecutionIntelligenceRunLeaseRepository _leases;
    private readonly IExecutionIntelligenceEventPublisher _events;
    private readonly IExecutionIntelligenceAccessEvaluator _access;
    private readonly ExecutionIntelligenceOptions _options;
    private readonly ILogger<ExecutionPredictiveIntelligenceService> _logger;

    public ExecutionPredictiveIntelligenceService(
        IExecutionIntelligenceRepository repository,
        ITaskFeatureEngineeringService features,
        IConfigurableTaskRiskScoringEngine scoring,
        IIntelligenceRecommendationEngine recommendations,
        IExecutionModelRegistryService models,
        IExecutionIntelligenceRunLeaseRepository leases,
        IExecutionIntelligenceEventPublisher events,
        IExecutionIntelligenceAccessEvaluator access,
        IOptions<ExecutionIntelligenceOptions> options,
        ILogger<ExecutionPredictiveIntelligenceService> logger)
    {
        _repository=repository??throw new ArgumentNullException(nameof(repository));
        _features=features??throw new ArgumentNullException(nameof(features));
        _scoring=scoring??throw new ArgumentNullException(nameof(scoring));
        _recommendations=recommendations??throw new ArgumentNullException(nameof(recommendations));
        _models=models??throw new ArgumentNullException(nameof(models));
        _leases=leases??throw new ArgumentNullException(nameof(leases));
        _events=events??throw new ArgumentNullException(nameof(events));
        _access=access??throw new ArgumentNullException(nameof(access));
        _options=options?.Value??throw new ArgumentNullException(nameof(options));
        _logger=logger??throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IntelligenceRunSummary> RunAsync(string databaseCode,string? projectCode=null,CancellationToken cancellationToken=default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        var db=databaseCode.Trim();
        if(!_options.Enabled) return new(){RunId=Guid.Empty,DatabaseCode=db,Status="Disabled",StartedAtUtc=DateTime.UtcNow,CompletedAtUtc=DateTime.UtcNow};

        var scopeKey=$"{db}:{projectCode?.Trim() ?? "ALL"}:{_options.DefaultModelCode}";
        var lease=await _leases.TryAcquireAsync(db,scopeKey,TimeSpan.FromMinutes(_options.TenantTimeoutMinutes+5),cancellationToken);
        if(!lease.Acquired) return new(){RunId=Guid.Empty,DatabaseCode=db,Status="SkippedLeaseBusy",StartedAtUtc=DateTime.UtcNow,CompletedAtUtc=DateTime.UtcNow};

        Guid runId=Guid.Empty; var started=DateTime.UtcNow;
        try
        {
            var model=await _models.GetRequiredActiveAsync(db,cancellationToken);
            runId=await _repository.BeginRunAsync(db,model.Version,cancellationToken);
            var projects=string.IsNullOrWhiteSpace(projectCode)?await _repository.GetProjectCodesAsync(db,cancellationToken):new[]{projectCode.Trim()};
            var taskCount=0;var atRisk=0;var critical=0;var recommendationCount=0;var projectCount=0;

            foreach(var project in projects)
            {
                cancellationToken.ThrowIfCancellationRequested();
                var sourceRows=await _repository.LoadTaskSourcesAsync(db,project,cancellationToken);
                var statusByTask=sourceRows.ToDictionary(x=>x.TaskId,x=>x.ExecutionState??x.Status??string.Empty,StringComparer.OrdinalIgnoreCase);
                var forecasts=new List<TaskForecast>(sourceRows.Count);
                foreach(var original in sourceRows)
                {
                    var dependencyIds=ParseDependencyIds(original.Predecessor);
                    var open=dependencyIds.Count(id=>!statusByTask.TryGetValue(id,out var state)||!string.Equals(state,"Completed",StringComparison.OrdinalIgnoreCase));
                    var source=original with{TotalDependencyCount=dependencyIds.Count,OpenDependencyCount=open};
                    var features=_features.Build(source,DateTime.UtcNow);
                    var forecast=_scoring.Score(db,runId,features,model) with{ModelVersionId=model.ModelVersionId};
                    var recs=_recommendations.Build(forecast,features,_options.MaximumRecommendationsPerTask);
                    await _repository.SaveTaskForecastAsync(features,forecast,recs,cancellationToken);
                    forecasts.Add(forecast);taskCount++;recommendationCount+=recs.Count;
                    if(forecast.RiskScore>=model.HighThreshold)atRisk++;
                    if(forecast.RiskScore>=model.CriticalThreshold)critical++;
                    if(forecast.RiskLevel=="Critical")await _events.PublishAsync(db,ExecutionIntelligenceConstants.Events.CriticalTaskRiskDetected,"Task",forecast.TaskId,new{forecast.ProjectCode,forecast.TaskId,forecast.RiskScore,forecast.ForecastEndUtc},runId,cancellationToken);
                }
                if(forecasts.Count>0){var pf=BuildProjectForecast(db,runId,project,forecasts,model);await _repository.SaveProjectForecastAsync(pf,cancellationToken);projectCount++;}
                await _leases.RenewAsync(db,scopeKey,lease.LeaseToken,TimeSpan.FromMinutes(_options.TenantTimeoutMinutes+5),cancellationToken);
            }
            var summary=new IntelligenceRunSummary{RunId=runId,DatabaseCode=db,Status="Completed",StartedAtUtc=started,CompletedAtUtc=DateTime.UtcNow,ProjectCount=projectCount,TaskCount=taskCount,AtRiskTaskCount=atRisk,CriticalTaskCount=critical,RecommendationCount=recommendationCount};
            await _repository.CompleteRunAsync(summary,cancellationToken);
            await _events.PublishAsync(db,ExecutionIntelligenceConstants.Events.IntelligenceRunCompleted,"IntelligenceRun",runId.ToString(),summary,runId,cancellationToken);
            return summary;
        }
        catch(Exception ex)
        {
            if(runId!=Guid.Empty)await _repository.FailRunAsync(db,runId,ex.ToString(),CancellationToken.None);
            await _events.PublishAsync(db,ExecutionIntelligenceConstants.Events.IntelligenceRunFailed,"IntelligenceRun",runId.ToString(),new{Error=ex.Message},runId==Guid.Empty?Guid.NewGuid():runId,CancellationToken.None);
            _logger.LogError(ex,"Execution predictive intelligence failed. DatabaseCode: {DatabaseCode}, RunId: {RunId}",db,runId);throw;
        }
        finally{await _leases.ReleaseAsync(db,scopeKey,lease.LeaseToken,CancellationToken.None);}
    }

    public async Task<IntelligenceDashboard> GetDashboardAsync(string databaseCode,string? projectCode=null,int take=25,CancellationToken cancellationToken=default)
    { await _access.DemandViewAsync(databaseCode,projectCode,cancellationToken); return await _repository.GetDashboardAsync(databaseCode.Trim(),projectCode,take,cancellationToken); }

    private static IReadOnlyList<string> ParseDependencyIds(string? value)
    {
        if(string.IsNullOrWhiteSpace(value))return Array.Empty<string>();var result=new List<string>();
        foreach(var token in value.Split([',',';'],StringSplitOptions.RemoveEmptyEntries|StringSplitOptions.TrimEntries)){var match=Regex.Match(token,@"^(?<id>\d+)",RegexOptions.CultureInvariant,TimeSpan.FromMilliseconds(250));if(match.Success)result.Add(match.Groups["id"].Value);}return result.Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
    }

    private static ProjectForecast BuildProjectForecast(string db,Guid runId,string project,IReadOnlyList<TaskForecast> tasks,ExecutionRiskModelDefinition model)
    {
        var active=tasks.Where(x=>x.ForecastStatus is not "Completed" and not "Cancelled").ToArray();
        var avg=active.Length==0?0m:active.Average(x=>x.RiskScore);var probability=active.Length==0?1m:active.Average(x=>x.ForecastCompletionProbability);
        var end=active.Select(x=>x.ForecastEndUtc).Where(x=>x.HasValue).DefaultIfEmpty().Max();var baseline=tasks.Select(x=>x.BaselineEndUtc).Where(x=>x.HasValue).DefaultIfEmpty().Max();
        var delay=end.HasValue&&baseline.HasValue?Math.Max(0,(int)Math.Ceiling((end.Value.Date-baseline.Value.Date).TotalDays)):0;
        var level=avg>=model.CriticalThreshold?"Critical":avg>=model.HighThreshold?"High":avg>=model.ModerateThreshold?"Moderate":"Low";
        return new(){ForecastId=Guid.NewGuid(),RunId=runId,DatabaseCode=db,ProjectCode=project,CalculatedAtUtc=DateTime.UtcNow,TotalTasks=tasks.Count,ActiveTasks=active.Length,AtRiskTasks=active.Count(x=>x.RiskScore>=model.HighThreshold),CriticalTasks=active.Count(x=>x.RiskScore>=model.CriticalThreshold),AverageRiskScore=Math.Round(avg,2),ForecastCompletionProbability=Math.Round(probability,4),ForecastProjectEndUtc=end,ForecastDelayDays=delay,RiskLevel=level,ConfidenceScore=tasks.Count==0?0m:Math.Round(tasks.Average(x=>x.ConfidenceScore),4),ModelVersionId=model.ModelVersionId,ModelVersion=model.Version};
    }
}
