using Hangfire;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Models;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Governance.Platform.Jobs;

public interface IExecutionGovernanceRecurringJob{Task RunAsync(CancellationToken cancellationToken=default);}
public sealed class ExecutionGovernanceRecurringJob:IExecutionGovernanceRecurringJob
{
    private readonly IConfiguredDatabaseCatalog _databases;private readonly IWorkflowIntegrityRepository _integrity;private readonly IWorkflowSlaService _sla;private readonly IExecutionHealthService _health;private readonly ILogger<ExecutionGovernanceRecurringJob> _logger;
    public ExecutionGovernanceRecurringJob(IConfiguredDatabaseCatalog databases,IWorkflowIntegrityRepository integrity,IWorkflowSlaService sla,IExecutionHealthService health,ILogger<ExecutionGovernanceRecurringJob> logger){_databases=databases;_integrity=integrity;_sla=sla;_health=health;_logger=logger;}
    [DisableConcurrentExecution(1800)] [AutomaticRetry(Attempts=2,DelaysInSeconds=new[]{60,300})]
    public async Task RunAsync(CancellationToken cancellationToken=default){foreach(var db in _databases.GetConfiguredDatabaseCodes()){try{await _sla.MaterializeMissingInstancesAsync(db,cancellationToken);await _sla.EvaluateAsync(db,cancellationToken);await _integrity.ScanAsync(new WorkflowIntegrityScanRequest{DatabaseCode=db,Actor=new GovernanceActor("SYSTEM","Execution Governance")},cancellationToken);await _health.CaptureAsync(db,cancellationToken);}catch(Exception ex){_logger.LogError(ex,"Execution governance cycle failed for {DatabaseCode}",db);}}}
}
