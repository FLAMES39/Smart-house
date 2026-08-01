using SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;

public interface IExecutionOutboxOperationsRepository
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

    Task<ExecutionOutboxOperationsOverview> GetOverviewAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxOperationsPage> SearchAsync(
        string databaseCode,
        ExecutionOutboxOperationsFilter filter,
        CancellationToken cancellationToken = default);

    Task<ExecutionOutboxEventDetails?> GetEventAsync(
        string databaseCode,
        Guid eventId,
        CancellationToken cancellationToken = default);
}
