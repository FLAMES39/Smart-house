namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionOutboxJob
{
    Task DispatchDatabaseAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default);
}
