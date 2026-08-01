using SmartHouse.Modules.Execution.Outbox.Models;

namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionOutboxRepository
{
    Task<bool> TryAcquireDispatcherLeaseAsync(
        string databaseCode,
        string workerId,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<bool> RenewDispatcherLeaseAsync(
        string databaseCode,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task ReleaseDispatcherLeaseAsync(
        string databaseCode,
        Guid lockToken,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionOutboxRecord>> ClaimBatchAsync(
        string databaseCode,
        string workerId,
        Guid eventLockToken,
        int batchSize,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<bool> RenewEventLeaseAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task MarkPublishedAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        CancellationToken cancellationToken = default);

    Task ScheduleRetryAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        DateTime availableAtUtc,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default);

    Task MarkDeadLetterAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default);

    Task<int> RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<ExecutionHandlerDeliveryLease> TryAcquireHandlerDeliveryAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        string workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task MarkHandlerCompletedAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        CancellationToken cancellationToken = default);

    Task MarkHandlerFailedAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        bool permanent,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default);
}
