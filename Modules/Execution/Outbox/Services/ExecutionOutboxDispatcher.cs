using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Constants;
using SmartHouse.Modules.Execution.Outbox.Exceptions;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Models;
using SmartHouse.Modules.Execution.Outbox.Options;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Outbox.Services;

public sealed class ExecutionOutboxDispatcher
    : IExecutionOutboxDispatcher
{
    private readonly IConfiguredDatabaseCatalog _databaseCatalog;
    private readonly IExecutionOutboxRepository _repository;
    private readonly IExecutionEventRouter _router;
    private readonly IExecutionOutboxRetryPolicy _retryPolicy;
    private readonly ExecutionOutboxOptions _options;
    private readonly ILogger<ExecutionOutboxDispatcher> _logger;

    public ExecutionOutboxDispatcher(
        IConfiguredDatabaseCatalog databaseCatalog,
        IExecutionOutboxRepository repository,
        IExecutionEventRouter router,
        IExecutionOutboxRetryPolicy retryPolicy,
        IOptions<ExecutionOutboxOptions> options,
        ILogger<ExecutionOutboxDispatcher> logger)
    {
        _databaseCatalog = databaseCatalog;
        _repository = repository;
        _router = router;
        _retryPolicy = retryPolicy;
        _options = options.Value;
        _logger = logger;
    }

    public async Task<ExecutionOutboxDispatchSummary>
        DispatchAvailableAsync(
            string databaseCode,
            CancellationToken cancellationToken = default)
    {
        var normalizedDatabase =
            _databaseCatalog.RequireConfiguredDatabaseCode(
                databaseCode);

        var startedAtUtc = DateTime.UtcNow;
        var workerId = BuildWorkerId();
        var dispatcherLockToken = Guid.NewGuid();

        var leaseAcquired =
            await _repository.TryAcquireDispatcherLeaseAsync(
                normalizedDatabase,
                workerId,
                dispatcherLockToken,
                TimeSpan.FromSeconds(
                    _options.DispatcherLeaseSeconds),
                cancellationToken);

        if (!leaseAcquired)
        {
            return new ExecutionOutboxDispatchSummary
            {
                DatabaseCode = normalizedDatabase,
                WorkerId = workerId,
                DispatcherLeaseAcquired = false,
                StartedAtUtc = startedAtUtc,
                CompletedAtUtc = DateTime.UtcNow
            };
        }

        var batches = 0;
        var claimed = 0;
        var published = 0;
        var retried = 0;
        var deadLettered = 0;
        var deferred = 0;

        try
        {
            while (
                batches < _options.MaxBatchesPerRun &&
                !cancellationToken.IsCancellationRequested)
            {
                await RequireDispatcherLeaseRenewalAsync(
                    normalizedDatabase,
                    dispatcherLockToken,
                    cancellationToken);

                var eventLockToken = Guid.NewGuid();

                var batch = await _repository.ClaimBatchAsync(
                    normalizedDatabase,
                    workerId,
                    eventLockToken,
                    _options.BatchSize,
                    TimeSpan.FromSeconds(
                        _options.EventLeaseSeconds),
                    cancellationToken);

                if (batch.Count == 0)
                    break;

                batches++;
                claimed += batch.Count;

                foreach (var row in batch)
                {
                    cancellationToken.ThrowIfCancellationRequested();

                    await RequireDispatcherLeaseRenewalAsync(
                        normalizedDatabase,
                        dispatcherLockToken,
                        cancellationToken);

                    var outcome = await ProcessEventAsync(
                        normalizedDatabase,
                        workerId,
                        dispatcherLockToken,
                        eventLockToken,
                        row,
                        cancellationToken);

                    switch (outcome)
                    {
                        case EventOutcome.Published:
                            published++;
                            break;

                        case EventOutcome.Retry:
                            retried++;
                            break;

                        case EventOutcome.DeadLetter:
                            deadLettered++;
                            break;

                        case EventOutcome.Deferred:
                            deferred++;
                            break;
                    }
                }
            }
        }
        finally
        {
            try
            {
                await _repository.ReleaseDispatcherLeaseAsync(
                    normalizedDatabase,
                    dispatcherLockToken,
                    CancellationToken.None);
            }
            catch (Exception ex)
            {
                _logger.LogError(
                    ex,
                    "Failed to release execution outbox dispatcher lease. DatabaseCode: {DatabaseCode}, WorkerId: {WorkerId}",
                    normalizedDatabase,
                    workerId);
            }
        }

        return new ExecutionOutboxDispatchSummary
        {
            DatabaseCode = normalizedDatabase,
            WorkerId = workerId,
            DispatcherLeaseAcquired = true,
            BatchesClaimed = batches,
            EventsClaimed = claimed,
            EventsPublished = published,
            EventsRetried = retried,
            EventsDeadLettered = deadLettered,
            EventsDeferred = deferred,
            StartedAtUtc = startedAtUtc,
            CompletedAtUtc = DateTime.UtcNow
        };
    }

    public Task<int> RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        var normalizedDatabase =
            _databaseCatalog.RequireConfiguredDatabaseCode(
                databaseCode);

        return _repository.RecoverExpiredLeasesAsync(
            normalizedDatabase,
            cancellationToken);
    }

    private async Task<EventOutcome> ProcessEventAsync(
        string databaseCode,
        string workerId,
        Guid dispatcherLockToken,
        Guid eventLockToken,
        ExecutionOutboxRecord row,
        CancellationToken cancellationToken)
    {
        using var processingCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        var leaseLost = false;

        var heartbeatTask = RunHeartbeatAsync(
            databaseCode,
            row.EventId,
            dispatcherLockToken,
            eventLockToken,
            processingCts,
            () => leaseLost = true);

        try
        {
            var envelope = BuildEnvelope(
                databaseCode,
                row);

            await _router.RouteAsync(
                envelope,
                new ExecutionEventContext
                {
                    DatabaseCode = databaseCode,
                    WorkerId = workerId,
                    EventLockToken = eventLockToken,
                    DeliveryAttempt = row.AttemptCount
                },
                processingCts.Token);

            if (leaseLost)
            {
                throw new ExecutionEventTransientException(
                    ExecutionOutboxErrorCodes.EventLeaseLost,
                    $"The lease was lost while event {row.EventId:D} was being processed.");
            }

            await _repository.MarkPublishedAsync(
                databaseCode,
                row.EventId,
                eventLockToken,
                cancellationToken);

            _logger.LogInformation(
                "Execution outbox event published. DatabaseCode: {DatabaseCode}, EventId: {EventId}, EventType: {EventType}, Attempt: {Attempt}",
                databaseCode,
                row.EventId,
                row.EventType,
                row.AttemptCount);

            return EventOutcome.Published;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            await TryScheduleRetryAsync(
                databaseCode,
                eventLockToken,
                row,
                ExecutionOutboxErrorCodes.WorkerShutdown,
                "The worker stopped while processing the event.",
                DateTime.UtcNow.AddSeconds(15),
                CancellationToken.None);

            throw;
        }
        catch (JsonException ex)
        {
            await MarkPermanentFailureAsync(
                databaseCode,
                eventLockToken,
                row,
                ExecutionOutboxErrorCodes.InvalidPayloadJson,
                ex.ToString());

            return EventOutcome.DeadLetter;
        }
        catch (ExecutionEventDispatchException ex)
            when (ex.IsPermanent)
        {
            await MarkPermanentFailureAsync(
                databaseCode,
                eventLockToken,
                row,
                ex.ErrorCode,
                ex.ToString());

            return EventOutcome.DeadLetter;
        }
        catch (ExecutionEventDispatchException ex)
            when (string.Equals(
                ex.ErrorCode,
                ExecutionOutboxErrorCodes.NoHandler,
                StringComparison.OrdinalIgnoreCase))
        {
            var retryAt = DateTime.UtcNow.AddSeconds(
                _options.NoHandlerRetrySeconds);

            await TryScheduleRetryAsync(
                databaseCode,
                eventLockToken,
                row,
                ex.ErrorCode,
                ex.ToString(),
                retryAt,
                CancellationToken.None);

            return EventOutcome.Deferred;
        }
        catch (Exception ex)
        {
            if (row.AttemptCount >= _options.MaxAttempts)
            {
                await MarkPermanentFailureAsync(
                    databaseCode,
                    eventLockToken,
                    row,
                    ExecutionOutboxErrorCodes.MaximumAttemptsExceeded,
                    ex.ToString());

                return EventOutcome.DeadLetter;
            }

            var retryAt =
                _retryPolicy.CalculateNextAttemptUtc(
                    row.EventId,
                    row.AttemptCount,
                    DateTime.UtcNow);

            var errorCode =
                ex is ExecutionEventDispatchException dispatchException
                    ? dispatchException.ErrorCode
                    : ExecutionOutboxErrorCodes.UnexpectedFailure;

            await TryScheduleRetryAsync(
                databaseCode,
                eventLockToken,
                row,
                errorCode,
                ex.ToString(),
                retryAt,
                CancellationToken.None);

            return EventOutcome.Retry;
        }
        finally
        {
            processingCts.Cancel();

            try
            {
                await heartbeatTask;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task RunHeartbeatAsync(
        string databaseCode,
        Guid eventId,
        Guid dispatcherLockToken,
        Guid eventLockToken,
        CancellationTokenSource processingCts,
        Action onLeaseLost)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(
                _options.HeartbeatSeconds));

        try
        {
            while (await timer.WaitForNextTickAsync(
                       processingCts.Token))
            {
                var dispatcherRenewed =
                    await _repository.RenewDispatcherLeaseAsync(
                        databaseCode,
                        dispatcherLockToken,
                        TimeSpan.FromSeconds(
                            _options.DispatcherLeaseSeconds),
                        processingCts.Token);

                var eventRenewed =
                    await _repository.RenewEventLeaseAsync(
                        databaseCode,
                        eventId,
                        eventLockToken,
                        TimeSpan.FromSeconds(
                            _options.EventLeaseSeconds),
                        processingCts.Token);

                if (dispatcherRenewed && eventRenewed)
                    continue;

                onLeaseLost();
                processingCts.Cancel();
                return;
            }
        }
        catch (OperationCanceledException)
            when (processingCts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Execution outbox heartbeat failed. DatabaseCode: {DatabaseCode}, EventId: {EventId}",
                databaseCode,
                eventId);

            onLeaseLost();
            processingCts.Cancel();
        }
    }

    private async Task RequireDispatcherLeaseRenewalAsync(
        string databaseCode,
        Guid dispatcherLockToken,
        CancellationToken cancellationToken)
    {
        var renewed =
            await _repository.RenewDispatcherLeaseAsync(
                databaseCode,
                dispatcherLockToken,
                TimeSpan.FromSeconds(
                    _options.DispatcherLeaseSeconds),
                cancellationToken);

        if (!renewed)
        {
            throw new ExecutionEventTransientException(
                ExecutionOutboxErrorCodes.DispatcherLeaseLost,
                $"The dispatcher lease for database '{databaseCode}' was lost.");
        }
    }

    private async Task MarkPermanentFailureAsync(
        string databaseCode,
        Guid eventLockToken,
        ExecutionOutboxRecord row,
        string errorCode,
        string error)
    {
        await _repository.MarkDeadLetterAsync(
            databaseCode,
            row.EventId,
            eventLockToken,
            errorCode,
            error,
            CancellationToken.None);

        _logger.LogError(
            "Execution outbox event moved to dead letter. DatabaseCode: {DatabaseCode}, EventId: {EventId}, EventType: {EventType}, ErrorCode: {ErrorCode}",
            databaseCode,
            row.EventId,
            row.EventType,
            errorCode);
    }

    private async Task TryScheduleRetryAsync(
        string databaseCode,
        Guid eventLockToken,
        ExecutionOutboxRecord row,
        string errorCode,
        string error,
        DateTime retryAtUtc,
        CancellationToken cancellationToken)
    {
        try
        {
            await _repository.ScheduleRetryAsync(
                databaseCode,
                row.EventId,
                eventLockToken,
                retryAtUtc,
                errorCode,
                error,
                cancellationToken);
        }
        catch (Exception persistenceError)
        {
            _logger.LogError(
                persistenceError,
                "Failed to schedule execution outbox retry. DatabaseCode: {DatabaseCode}, EventId: {EventId}",
                databaseCode,
                row.EventId);

            throw;
        }
    }

    private static ExecutionEventEnvelope BuildEnvelope(
        string databaseCode,
        ExecutionOutboxRecord row)
    {
        if (row.EventId == Guid.Empty ||
            row.CorrelationId == Guid.Empty ||
            string.IsNullOrWhiteSpace(row.AggregateType) ||
            string.IsNullOrWhiteSpace(row.AggregateId) ||
            string.IsNullOrWhiteSpace(row.EventType))
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Event {row.EventId:D} contains incomplete envelope metadata.");
        }

        if (row.SchemaVersion <= 0)
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.UnsupportedSchemaVersion,
                $"Event {row.EventId:D} contains schema version {row.SchemaVersion}.");
        }

        using var document = JsonDocument.Parse(
            row.PayloadJson,
            new JsonDocumentOptions
            {
                AllowTrailingCommas = false,
                CommentHandling = JsonCommentHandling.Disallow,
                MaxDepth = 64
            });

        return new ExecutionEventEnvelope
        {
            EventId = row.EventId,
            CommandId = row.CommandId,
            CorrelationId = row.CorrelationId,
            DatabaseCode = databaseCode,
            AggregateType = row.AggregateType.Trim(),
            AggregateId = row.AggregateId.Trim(),
            EventType = row.EventType.Trim(),
            SchemaVersion = row.SchemaVersion,
            DeliveryAttempt = row.AttemptCount,
            OccurredAtUtc = row.OccurredAtUtc,
            Payload = document.RootElement.Clone()
        };
    }

    private static string BuildWorkerId()
    {
        var processId = Environment.ProcessId;
        var machine = Environment.MachineName;
        var invocation = Guid.NewGuid().ToString("N")[..12];

        return $"{machine}:{processId}:{invocation}";
    }

    private enum EventOutcome
    {
        Published,
        Retry,
        DeadLetter,
        Deferred
    }
}
