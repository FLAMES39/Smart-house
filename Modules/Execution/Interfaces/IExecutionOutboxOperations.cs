using SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;

public interface IExecutionOutboxOperationsService
{
    Task<ExecutionOutboxOperationResult> RequeueDeadLetterAsync(
        RequeueDeadLetterEventCommand command,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxOperationResult> ReplayHandlerAsync(
        ReplayExecutionHandlerCommand command,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxOperationResult> IgnoreEventAsync(
        IgnoreExecutionOutboxEventCommand command,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxOperationResult> ReleaseExpiredLeaseAsync(
        ReleaseExecutionOutboxLeaseCommand command,
        CancellationToken cancellationToken = default);
}

public interface IExecutionOutboxOperationsQueryService
{
    Task<ExecutionOutboxOperationsOverview> GetOverviewAsync(
        string databaseCode,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxOperationsPage> SearchAsync(
        string databaseCode,
        ExecutionOutboxOperationsFilter filter,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxEventDetails?> GetEventAsync(
        string databaseCode,
        Guid eventId,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default);
}

public interface IExecutionOutboxOperationsAccessEvaluator
{
    Task<bool> HasPermissionAsync(
        string databaseCode,
        ExecutionOutboxOperationsActor actor,
        string permissionCode,
        CancellationToken cancellationToken = default);
}
