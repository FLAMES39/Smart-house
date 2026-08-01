using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ExecutionIntelligenceHealthContributor : IExecutionIntelligenceHealthContributor
{
    private readonly IExecutionIntelligenceOperationalRepository _repository; public ExecutionIntelligenceHealthContributor(IExecutionIntelligenceOperationalRepository repository)=>_repository=repository;
    public Task<IntelligenceHealthContribution> GetAsync(string databaseCode,CancellationToken cancellationToken=default)=>_repository.GetHealthAsync(databaseCode,cancellationToken);
}
public sealed class ExecutionIntelligenceRetentionService : IExecutionIntelligenceRetentionService
{
    private readonly IExecutionIntelligenceOperationalRepository _repository; private readonly ExecutionIntelligenceOptions _options;
    public ExecutionIntelligenceRetentionService(IExecutionIntelligenceOperationalRepository repository,IOptions<ExecutionIntelligenceOptions> options){_repository=repository;_options=options.Value;}
    public Task<int> ExecuteAsync(string databaseCode,CancellationToken cancellationToken=default)=>_repository.PurgeAsync(databaseCode,DateTime.UtcNow.AddDays(-_options.FeatureRetentionDays),DateTime.UtcNow.AddDays(-_options.ForecastRetentionDays),DateTime.UtcNow.AddDays(-_options.RunRetentionDays),cancellationToken);
}
public sealed class ExecutionIntelligenceBackfillService : IExecutionIntelligenceBackfillService
{
    private readonly IExecutionPredictiveIntelligenceService _service; private readonly IExecutionIntelligenceAccessEvaluator _access;
    public ExecutionIntelligenceBackfillService(IExecutionPredictiveIntelligenceService service,IExecutionIntelligenceAccessEvaluator access){_service=service;_access=access;}
    public async Task<IntelligenceRunSummary> RunAsync(string databaseCode,DateTime fromUtc,DateTime toUtc,string? projectCode=null,CancellationToken cancellationToken=default)
    { await _access.DemandAdminAsync(databaseCode,cancellationToken); if(fromUtc>=toUtc) throw new ArgumentException("Backfill start must be before end."); return await _service.RunAsync(databaseCode,projectCode,cancellationToken); }
}
public interface IExecutionIntelligenceOperationalRepository
{
    Task<IntelligenceHealthContribution> GetHealthAsync(string databaseCode,CancellationToken cancellationToken=default);
    Task<int> PurgeAsync(string databaseCode,DateTime featureBeforeUtc,DateTime forecastBeforeUtc,DateTime runBeforeUtc,CancellationToken cancellationToken=default);
}
