using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ForecastOutcomeService : IForecastOutcomeService
{
    private readonly IForecastOutcomeRepository _repository;
    public ForecastOutcomeService(IForecastOutcomeRepository repository)=>_repository=repository;
    public Task CaptureAsync(ForecastOutcomeCapture outcome,CancellationToken cancellationToken=default)
    { if(string.IsNullOrWhiteSpace(outcome.DatabaseCode)||string.IsNullOrWhiteSpace(outcome.ProjectCode)||string.IsNullOrWhiteSpace(outcome.TaskId)) throw new ArgumentException("Database, project and task are required."); return _repository.CaptureAsync(outcome,cancellationToken); }
}

public sealed class ExecutionModelEvaluationService : IExecutionModelEvaluationService
{
    private readonly IExecutionModelRegistryService _models; private readonly IForecastOutcomeRepository _outcomes; private readonly IExecutionModelMetricRepository _metrics; private readonly ExecutionIntelligenceOptions _options;
    public ExecutionModelEvaluationService(IExecutionModelRegistryService models,IForecastOutcomeRepository outcomes,IExecutionModelMetricRepository metrics,IOptions<ExecutionIntelligenceOptions> options)
    { _models=models;_outcomes=outcomes;_metrics=metrics;_options=options.Value; }

    public async Task<IReadOnlyList<ModelEvaluationMetric>> EvaluateAsync(string databaseCode,CancellationToken cancellationToken=default)
    {
        //var model=await _models.GetRequiredActiveAsync(databaseCode,cancellationToken); var to=DateTime.UtcNow; var from=to.AddDays(-90);
        //var samples=await _outcomes.GetEvaluationSamplesAsync(databaseCode,model.ModelVersionId,from,to,cancellationToken);
        //if(samples.Count==0) return Array.Empty<ModelEvaluationMetric>();
        //decimal mae=samples.Average(x=>Math.Abs(x.DelayErrorDays));
        //decimal brier=samples.Average(x=>{var actual=x.CompletedOnTime?1m:0m;var d=x.Probability-actual;return d*d;});
        //var predictedHigh=samples.Where(x=>x.Probability<0.5m).ToArray();
        //decimal precision=predictedHigh.Length==0?0m:predictedHigh.Count(x=>!x.CompletedOnTime)/(decimal)predictedHigh.Length;
        //var status=brier>=_options.DriftCriticalThreshold?"Critical":brier>=_options.DriftWarningThreshold?"Warning":"Healthy";
        //var result=new[]{Metric(model,"MAE_DELAY_DAYS",mae,samples.Count,from,to,status),Metric(model,"BRIER_SCORE",brier,samples.Count,from,to,status),Metric(model,"HIGH_RISK_PRECISION",precision,samples.Count,from,to,status)};
        //await _metrics.SaveAsync(databaseCode,result,cancellationToken); return result;
        var model = await _models.GetRequiredActiveAsync(
            databaseCode,
            cancellationToken);

                var to = DateTime.UtcNow;
                var from = to.AddDays(-90);

                var samples =
                    await _outcomes.GetEvaluationSamplesAsync(
                        databaseCode,
                        model.ModelVersionId,
                        from,
                        to,
                        cancellationToken);

                if (samples.Count == 0)
                {
                    return Array.Empty<ModelEvaluationMetric>();
                }

                decimal mae = samples.Average(
                    sample =>
                        (decimal)Math.Abs(sample.DelayErrorDays));

                decimal brier = samples.Average(
                    sample =>
                    {
                        var actual =
                            sample.CompletedOnTime
                                ? 1m
                                : 0m;

                        var difference =
                            sample.Probability - actual;

                        return difference * difference;
                    });

                var predictedHighRisk = samples
                    .Where(sample => sample.Probability < 0.5m)
                    .ToArray();

                decimal precision =
                    predictedHighRisk.Length == 0
                        ? 0m
                        : predictedHighRisk.Count(
                              sample => !sample.CompletedOnTime)
                          / (decimal)predictedHighRisk.Length;

                var status =
                    brier >= _options.DriftCriticalThreshold
                        ? "Critical"
                        : brier >= _options.DriftWarningThreshold
                            ? "Warning"
                            : "Healthy";

                var result = new[]
                {
            Metric(
                model,
                "MAE_DELAY_DAYS",
                mae,
                samples.Count,
                from,
                to,
                status),

            Metric(
                model,
                "BRIER_SCORE",
                brier,
                samples.Count,
                from,
                to,
                status),

            Metric(
                model,
                "HIGH_RISK_PRECISION",
                precision,
                samples.Count,
                from,
                to,
                status)
        };

        await _metrics.SaveAsync(
            databaseCode,
            result,
            cancellationToken);

        return result;
    }
    private static ModelEvaluationMetric Metric(ExecutionRiskModelDefinition m,string code,decimal value,int n,DateTime from,DateTime to,string status)=>new(){MetricId=Guid.NewGuid(),ModelVersionId=m.ModelVersionId,MetricCode=code,MetricValue=Math.Round(value,6),SampleSize=n,WindowStartUtc=from,WindowEndUtc=to,Status=status};
}

public interface IExecutionModelMetricRepository { 
    Task SaveAsync(string databaseCode,IReadOnlyCollection<ModelEvaluationMetric> metrics,CancellationToken cancellationToken=default);
    Task<IReadOnlyList<ModelEvaluationMetric>> GetLatestAsync(
        string databaseCode,
        IReadOnlyCollection<Guid> modelVersionIds,
        CancellationToken cancellationToken = default);
}
