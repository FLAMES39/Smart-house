using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Constants;
using SmartHouse.Modules.Execution.Outbox.Exceptions;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Models;
using SmartHouse.Modules.Execution.Outbox.Options;

namespace SmartHouse.Modules.Execution.Outbox.Services;

public sealed class ExecutionEventRouter
    : IExecutionEventRouter
{
    private readonly IReadOnlyList<IExecutionEventHandler> _handlers;
    private readonly IExecutionOutboxRepository _repository;
    private readonly ExecutionHandlerLeaseHeartbeat _handlerLeaseHeartbeat;
    private readonly ExecutionOutboxOptions _options;
    private readonly ILogger<ExecutionEventRouter> _logger;

    public ExecutionEventRouter(
        IEnumerable<IExecutionEventHandler> handlers,
        IExecutionOutboxRepository repository,
        ExecutionHandlerLeaseHeartbeat handlerLeaseHeartbeat,
        IOptions<ExecutionOutboxOptions> options,
        ILogger<ExecutionEventRouter> logger)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));

        _handlerLeaseHeartbeat = handlerLeaseHeartbeat
            ?? throw new ArgumentNullException(
                nameof(handlerLeaseHeartbeat));

        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value
            ?? throw new InvalidOperationException(
                "Execution outbox configuration is unavailable.");

        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));

        _handlers = handlers
            .OrderBy(handler => handler.Order)
            .ThenBy(
                handler => handler.HandlerName,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();

        ValidateUniqueHandlerNames(_handlers);
    }

    public async Task RouteAsync(
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentNullException.ThrowIfNull(context);

        ValidateEnvelope(envelope);
        ValidateContext(context);

        var handlers = _handlers
            .Where(handler =>
                handler.CanHandle(envelope.EventType))
            .ToArray();

        if (handlers.Length == 0)
        {
            throw new ExecutionEventTransientException(
                ExecutionOutboxErrorCodes.NoHandler,
                $"No execution-event handler is registered for " +
                $"event type '{envelope.EventType}'.");
        }

        foreach (var handler in handlers)
        {
            cancellationToken.ThrowIfCancellationRequested();

            await ExecuteHandlerAsync(
                handler,
                envelope,
                context,
                cancellationToken);
        }
    }

    private async Task ExecuteHandlerAsync(
        IExecutionEventHandler handler,
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken)
    {
        var handlerName = handler.HandlerName.Trim();

        var delivery =
            await _repository.TryAcquireHandlerDeliveryAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                context.WorkerId,
                TimeSpan.FromSeconds(
                    _options.HandlerLeaseSeconds),
                cancellationToken);

        if (delivery.AlreadyCompleted)
        {
            _logger.LogDebug(
                "Execution event handler already completed. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
                "EventType: {EventType}, Handler: {Handler}",
                context.DatabaseCode,
                envelope.EventId,
                envelope.EventType,
                handlerName);

            return;
        }

        if (!delivery.Acquired)
        {
            var reason = delivery.Busy
                ? "is currently being processed by another worker"
                : "could not acquire its delivery lease";

            throw new ExecutionEventTransientException(
                ExecutionOutboxErrorCodes.HandlerBusy,
                $"Handler '{handlerName}' {reason} for event " +
                $"{envelope.EventId:D}.");
        }

        if (delivery.LockToken == Guid.Empty)
        {
            throw new ExecutionEventTransientException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Handler delivery lease for '{handlerName}' and event " +
                $"{envelope.EventId:D} did not contain a valid lock token.");
        }

        using var handlerCancellation =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        var heartbeatTask =
            _handlerLeaseHeartbeat.RunAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                handlerCancellation);

        try
        {
            _logger.LogDebug(
                "Execution event handler started. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
                "EventType: {EventType}, Handler: {Handler}, " +
                "HandlerAttempt: {HandlerAttempt}, EventAttempt: {EventAttempt}",
                context.DatabaseCode,
                envelope.EventId,
                envelope.EventType,
                handlerName,
                delivery.AttemptCount,
                context.DeliveryAttempt);

            await handler.HandleAsync(
                envelope,
                context,
                handlerCancellation.Token);

            /*
             * A handler may ignore cancellation or may complete at almost
             * the same moment the heartbeat reports a lost lease.
             *
             * Therefore, the lease-loss state must be checked explicitly
             * before the delivery is marked as completed.
             */
            if (handlerCancellation.IsCancellationRequested &&
                !cancellationToken.IsCancellationRequested)
            {
                throw CreateHandlerLeaseLostException(
                    envelope.EventId,
                    handlerName);
            }

            await _repository.MarkHandlerCompletedAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                cancellationToken);

            _logger.LogInformation(
                "Execution event handler completed. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
                "EventType: {EventType}, Handler: {Handler}, " +
                "HandlerAttempt: {HandlerAttempt}",
                context.DatabaseCode,
                envelope.EventId,
                envelope.EventType,
                handlerName,
                delivery.AttemptCount);
        }
        catch (OperationCanceledException ex)
            when (
                handlerCancellation.IsCancellationRequested &&
                !cancellationToken.IsCancellationRequested)
        {
            var leaseException =
                CreateHandlerLeaseLostException(
                    envelope.EventId,
                    handlerName,
                    ex);

            await TryRecordHandlerFailureAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                permanent: false,
                leaseException.ErrorCode,
                leaseException.ToString(),
                CancellationToken.None);

            throw leaseException;
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            await TryRecordHandlerFailureAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                permanent: false,
                ExecutionOutboxErrorCodes.WorkerShutdown,
                "Handler execution was cancelled because the " +
                "execution outbox worker is shutting down.",
                CancellationToken.None);

            throw;
        }
        catch (ExecutionEventDispatchException ex)
        {
            await TryRecordHandlerFailureAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                ex.IsPermanent,
                ex.ErrorCode,
                ex.ToString(),
                CancellationToken.None);

            throw;
        }
        catch (Exception ex)
        {
            await TryRecordHandlerFailureAsync(
                context.DatabaseCode,
                envelope.EventId,
                handlerName,
                delivery.LockToken,
                permanent: false,
                ExecutionOutboxErrorCodes.HandlerFailed,
                ex.ToString(),
                CancellationToken.None);

            throw new ExecutionEventTransientException(
                ExecutionOutboxErrorCodes.HandlerFailed,
                $"Handler '{handlerName}' failed while processing " +
                $"event {envelope.EventId:D}.",
                ex);
        }
        finally
        {
            handlerCancellation.Cancel();

            try
            {
                await heartbeatTask;
            }
            catch (OperationCanceledException)
            {
                /*
                 * Expected when handler processing completes or when the
                 * application requests cancellation.
                 */
            }
            catch (Exception heartbeatException)
            {
                /*
                 * ExecutionHandlerLeaseHeartbeat already logs its internal
                 * failures. This secondary guard prevents a heartbeat cleanup
                 * failure from replacing the original handler exception.
                 */
                _logger.LogError(
                    heartbeatException,
                    "Unexpected failure while stopping execution handler " +
                    "lease heartbeat. DatabaseCode: {DatabaseCode}, " +
                    "EventId: {EventId}, Handler: {Handler}",
                    context.DatabaseCode,
                    envelope.EventId,
                    handlerName);
            }

            //handlerCancellation.Dispose();
        }
    }

    private async Task TryRecordHandlerFailureAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        bool permanent,
        string errorCode,
        string error,
        CancellationToken cancellationToken)
    {
        try
        {
            await _repository.MarkHandlerFailedAsync(
                databaseCode,
                eventId,
                handlerName,
                handlerLockToken,
                permanent,
                errorCode,
                error,
                cancellationToken);
        }
        catch (Exception persistenceError)
        {
            /*
             * Do not replace the original handler exception merely because
             * its failure record could not be persisted. The original
             * exception must continue to the dispatcher so the event-level
             * retry or dead-letter decision can still be made.
             */
            _logger.LogError(
                persistenceError,
                "Failed to persist execution handler failure. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
                "Handler: {Handler}, ErrorCode: {ErrorCode}, " +
                "Permanent: {Permanent}",
                databaseCode,
                eventId,
                handlerName,
                errorCode,
                permanent);
        }
    }

    private static ExecutionEventTransientException
        CreateHandlerLeaseLostException(
            Guid eventId,
            string handlerName,
            Exception? innerException = null)
    {
        return new ExecutionEventTransientException(
            ExecutionOutboxErrorCodes.HandlerLeaseLost,
            $"The delivery lease for handler '{handlerName}' was lost " +
            $"while processing event {eventId:D}.",
            innerException);
    }

    private static void ValidateUniqueHandlerNames(
        IReadOnlyList<IExecutionEventHandler> handlers)
    {
        var invalidHandler = handlers
            .FirstOrDefault(handler =>
                string.IsNullOrWhiteSpace(handler.HandlerName));

        if (invalidHandler is not null)
        {
            throw new InvalidOperationException(
                $"Execution event handler " +
                $"'{invalidHandler.GetType().FullName}' has an empty " +
                "handler name.");
        }

        var duplicate = handlers
            .GroupBy(
                handler => handler.HandlerName.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is null)
            return;

        var implementations = string.Join(
            ", ",
            duplicate.Select(handler =>
                handler.GetType().FullName ??
                handler.GetType().Name));

        throw new InvalidOperationException(
            $"Execution event handler name '{duplicate.Key}' is " +
            $"registered more than once. Implementations: " +
            $"{implementations}.");
    }

    private static void ValidateEnvelope(
        ExecutionEventEnvelope envelope)
    {
        if (envelope.EventId == Guid.Empty)
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                "Execution event ID is required.");
        }

        if (envelope.CorrelationId == Guid.Empty)
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Execution event {envelope.EventId:D} has no valid " +
                "correlation ID.");
        }

        if (string.IsNullOrWhiteSpace(envelope.DatabaseCode))
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Execution event {envelope.EventId:D} has no " +
                "database code.");
        }

        if (string.IsNullOrWhiteSpace(envelope.AggregateType))
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Execution event {envelope.EventId:D} has no " +
                "aggregate type.");
        }

        if (string.IsNullOrWhiteSpace(envelope.AggregateId))
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Execution event {envelope.EventId:D} has no " +
                "aggregate ID.");
        }

        if (string.IsNullOrWhiteSpace(envelope.EventType))
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                $"Execution event {envelope.EventId:D} has no " +
                "event type.");
        }

        if (envelope.SchemaVersion <= 0)
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.UnsupportedSchemaVersion,
                $"Execution event {envelope.EventId:D} has invalid " +
                $"schema version {envelope.SchemaVersion}.");
        }
    }

    private static void ValidateContext(
        ExecutionEventContext context)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            context.DatabaseCode);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            context.WorkerId);

        if (context.EventLockToken == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid event lock token is required.",
                nameof(context));
        }

        if (context.DeliveryAttempt <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(context),
                "The event delivery attempt must be greater than zero.");
        }
    }
}