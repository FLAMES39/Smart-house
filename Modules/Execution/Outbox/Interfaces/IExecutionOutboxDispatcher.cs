using SmartHouse.Modules.Execution.Outbox.Models;

namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionOutboxDispatcher
{
    Task<ExecutionOutboxDispatchSummary> DispatchAvailableAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<int> RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);
}
