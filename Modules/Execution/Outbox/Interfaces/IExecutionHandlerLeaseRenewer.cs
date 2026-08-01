namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionHandlerLeaseRenewer
{
    Task<bool> RenewAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);
}
