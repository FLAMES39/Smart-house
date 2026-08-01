using Hangfire;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Outbox.Jobs;

public sealed class ExecutionOutboxJob
    : IExecutionOutboxJob
{
    private readonly IExecutionOutboxDispatcher _dispatcher;
    private readonly ILogger<ExecutionOutboxJob> _logger;

    public ExecutionOutboxJob(
        IExecutionOutboxDispatcher dispatcher,
        ILogger<ExecutionOutboxJob> logger)
    {
        _dispatcher = dispatcher;
        _logger = logger;
    }

    [Queue("critical")]
    [AutomaticRetry(
        Attempts = 3,
        DelaysInSeconds = [15, 60, 180],
        OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task DispatchDatabaseAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        var summary =
            await _dispatcher.DispatchAvailableAsync(
                databaseCode,
                cancellationToken);

        _logger.LogInformation(
            "Execution outbox dispatch completed. DatabaseCode: {DatabaseCode}, LeaseAcquired: {LeaseAcquired}, Batches: {Batches}, Claimed: {Claimed}, Published: {Published}, Retried: {Retried}, DeadLettered: {DeadLettered}, Deferred: {Deferred}, DurationMs: {DurationMs}",
            summary.DatabaseCode,
            summary.DispatcherLeaseAcquired,
            summary.BatchesClaimed,
            summary.EventsClaimed,
            summary.EventsPublished,
            summary.EventsRetried,
            summary.EventsDeadLettered,
            summary.EventsDeferred,
            summary.Duration.TotalMilliseconds);
    }

    [Queue("critical")]
    [AutomaticRetry(
        Attempts = 3,
        DelaysInSeconds = [30, 120, 300],
        OnAttemptsExceeded = AttemptsExceededAction.Fail)]
    public async Task RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        var recovered =
            await _dispatcher.RecoverExpiredLeasesAsync(
                databaseCode,
                cancellationToken);

        if (recovered > 0)
        {
            _logger.LogWarning(
                "Recovered expired execution outbox leases. DatabaseCode: {DatabaseCode}, RecoveredRows: {RecoveredRows}",
                databaseCode,
                recovered);
        }
    }
}
