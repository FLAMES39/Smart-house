using SmartHouse.Modules.Execution.Intelligence.Interfaces;

namespace SmartHouse.Modules.Execution.Intelligence.Jobs;
public interface IExecutionIntelligenceTenantCatalog { Task<IReadOnlyList<string>> GetDatabaseCodesAsync(CancellationToken cancellationToken=default); }
public sealed class ExecutionIntelligenceRecoveryJob
{
    private readonly IExecutionIntelligenceTenantCatalog _tenants; private readonly IExecutionIntelligenceRunLeaseRepository _leases;
    public ExecutionIntelligenceRecoveryJob(IExecutionIntelligenceTenantCatalog tenants,IExecutionIntelligenceRunLeaseRepository leases){_tenants=tenants;_leases=leases;}
    public async Task RunAsync(CancellationToken token=default){foreach(var db in await _tenants.GetDatabaseCodesAsync(token))await _leases.RecoverStaleRunsAsync(db,DateTime.UtcNow.AddMinutes(-45),token);}
}
public sealed class ExecutionIntelligenceEvaluationJob
{
    private readonly IExecutionIntelligenceTenantCatalog _tenants;private readonly IExecutionModelEvaluationService _service;
    public ExecutionIntelligenceEvaluationJob(IExecutionIntelligenceTenantCatalog tenants,IExecutionModelEvaluationService service){_tenants=tenants;_service=service;}
    public async Task RunAsync(CancellationToken token=default){foreach(var db in await _tenants.GetDatabaseCodesAsync(token))await _service.EvaluateAsync(db,token);}
}
public sealed class ExecutionIntelligenceRetentionJob
{
    private readonly IExecutionIntelligenceTenantCatalog _tenants;private readonly IExecutionIntelligenceRetentionService _service;
    public ExecutionIntelligenceRetentionJob(IExecutionIntelligenceTenantCatalog tenants,IExecutionIntelligenceRetentionService service){_tenants=tenants;_service=service;}
    public async Task RunAsync(CancellationToken token=default){foreach(var db in await _tenants.GetDatabaseCodesAsync(token))await _service.ExecuteAsync(db,token);}
}
