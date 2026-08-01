using SmartHouse.Modules.Execution.Governance.Platform.Models;

namespace SmartHouse.Modules.Execution.Governance.Platform.Interfaces;

public interface IWorkflowIntegrityService
{
    Task<WorkflowIntegrityScanResult> ScanAsync(WorkflowIntegrityScanRequest request, CancellationToken cancellationToken = default);
    Task<GovernanceOperationResult> RepairAsync(WorkflowRepairCommand command, CancellationToken cancellationToken = default);
}

public interface IWorkflowIntegrityRepository
{
    Task<WorkflowIntegrityScanResult> ScanAsync(WorkflowIntegrityScanRequest request, CancellationToken cancellationToken = default);
    Task<GovernanceOperationResult> RepairAsync(WorkflowRepairCommand command, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkflowIntegrityIssue>> GetOpenIssuesAsync(string databaseCode, int take, CancellationToken cancellationToken = default);
}

public interface IBusinessTimeCalculator
{
    Task<DateTime> AddWorkingMinutesAsync(string databaseCode, string calendarCode, DateTime startUtc, int minutes, CancellationToken cancellationToken = default);
}

public interface IWorkflowSlaService
{
    Task<int> MaterializeMissingInstancesAsync(string databaseCode, CancellationToken cancellationToken = default);
    Task<int> EvaluateAsync(string databaseCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<WorkflowSlaInstance>> GetBreachedAsync(string databaseCode, int take, CancellationToken cancellationToken = default);
}

public interface IWorkflowDelegationService
{
    Task<GovernanceOperationResult> CreateAsync(string databaseCode, WorkflowDelegation delegation, GovernanceActor actor, CancellationToken cancellationToken = default);
    Task<GovernanceOperationResult> RevokeAsync(string databaseCode, Guid delegationId, string reason, GovernanceActor actor, CancellationToken cancellationToken = default);
    Task<string?> ResolveActingUserAsync(string databaseCode, string roleCode, string originalUserId, DateTime atUtc, CancellationToken cancellationToken = default);
}

public interface IExecutionHealthService
{
    Task<ExecutionHealthSnapshot> CaptureAsync(string databaseCode, CancellationToken cancellationToken = default);
    Task<GovernanceDashboard> GetDashboardAsync(string databaseCode, CancellationToken cancellationToken = default);
}
