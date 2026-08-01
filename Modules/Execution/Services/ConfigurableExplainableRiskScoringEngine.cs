using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public interface IConfigurableTaskRiskScoringEngine { TaskForecast Score(string databaseCode,Guid runId,TaskIntelligenceFeatures features,ExecutionRiskModelDefinition model); }

public sealed class ConfigurableExplainableRiskScoringEngine : IConfigurableTaskRiskScoringEngine
{
    public TaskForecast Score(string databaseCode,Guid runId,TaskIntelligenceFeatures f,ExecutionRiskModelDefinition model)
    {
        var signals=new Dictionary<string,(decimal Raw,decimal Normalized,string Name,string Explanation)>(StringComparer.OrdinalIgnoreCase)
        {
            ["SchedulePressure"]=(f.ScheduleVariancePercent,Clamp(Math.Max(0,-f.ScheduleVariancePercent)/100m),"Schedule pressure",$"Actual progress differs from expected progress by {f.ScheduleVariancePercent:N1} percentage points."),
            ["ProgressVelocity"]=(f.ProgressVelocityPerDay,Clamp(1m-(f.ProgressVelocityPerDay/5m)),"Progress velocity",$"Recent progress velocity is {f.ProgressVelocityPerDay:N2}% per day."),
            ["DependencyExposure"]=(f.DependencyExposurePercent,Clamp(f.DependencyExposurePercent/100m),"Dependency exposure",$"{f.OpenDependencyCount} of {f.TotalDependencyCount} dependencies remain open."),
            ["BlockedState"]=(f.IsBlocked?1:0,f.IsBlocked?1:0,"Blocked state",f.IsBlocked?"The task is blocked.":"The task is not blocked."),
            ["ReworkFrequency"]=(f.ReworkEventCount,Clamp(f.ReworkEventCount/5m),"Rework frequency",$"The task has {f.ReworkEventCount} rework event(s)."),
            ["StaleActivity"]=(f.DaysSinceLastActivity,Clamp(f.DaysSinceLastActivity/30m),"Stale activity",$"The last execution activity was {f.DaysSinceLastActivity} day(s) ago."),
            ["PausedState"]=(f.IsPaused?1:0,f.IsPaused?1:0,"Paused state",f.IsPaused?"The task is paused.":"The task is not paused."),
            ["ResourceConcentration"]=(f.ResourceConcentrationPercent,Clamp(f.ResourceConcentrationPercent/100m),"Resource concentration",$"The largest assignment carries {f.ResourceConcentrationPercent:N1}% of allocated units."),
            ["ResourceOverload"]=(f.ResourceLoadPercent,Clamp(Math.Max(0,f.ResourceLoadPercent-100m)/100m),"Resource overload",$"Combined resource load is {f.ResourceLoadPercent:N1}%."),
            ["DataQuality"]=(f.DataQualityScore,Clamp(1m-f.DataQualityScore/100m),"Data quality",$"Predictive data quality score is {f.DataQualityScore:N1}/100.")
        };
        var factors=new List<RiskFactor>(); decimal score=0;
        foreach(var (code,weight) in model.Weights)
        { if(!signals.TryGetValue(code,out var s))continue;var contribution=s.Normalized*weight*100m;score+=contribution;factors.Add(new(){SignalCode=code,SignalName=s.Name,RawValue=s.Raw,NormalizedValue=s.Normalized,Weight=weight,Contribution=Math.Round(contribution,2),Explanation=s.Explanation}); }
        score=Clamp(score/100m)*100m; var level=score>=model.CriticalThreshold?"Critical":score>=model.HighThreshold?"High":score>=model.ModerateThreshold?"Moderate":"Low";
        var probability=Clamp(1m-score/100m); var remaining=(double)Math.Max(0,f.EstimatedRemainingDays); var end=f.IsCompleted?f.ActualEndUtc:DateTime.UtcNow.AddDays(Math.Min(365,remaining)); var delay=f.BaselineEndUtc.HasValue?(int)Math.Ceiling((end!.Value-f.BaselineEndUtc.Value).TotalDays):0;
        return new(){ForecastId=Guid.NewGuid(),RunId=runId,DatabaseCode=databaseCode,ProjectCode=f.ProjectCode,TaskId=f.TaskId,TaskName=f.TaskName,CalculatedAtUtc=f.CalculatedAtUtc,BaselineEndUtc=f.BaselineEndUtc,ForecastEndUtc=end,ForecastCompletionProbability=Math.Round(probability,4),RiskScore=Math.Round(score,2),RiskLevel=level,ForecastStatus="Active",ForecastDelayDays=Math.Max(0,delay),ConfidenceScore=Math.Round(f.DataQualityScore/100m,4),ModelVersion=model.Version,Factors=factors};
    }
    private static decimal Clamp(decimal v)=>Math.Min(1m,Math.Max(0m,v));
}
