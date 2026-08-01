using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Outbox.Options;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiEvidenceCollector
    : IExecutionAiEvidenceCollector
{
    private readonly IExecutionHandlerRegistryInspector
        _handlerRegistry;

    private readonly IExecutionHealthService _health;
    private readonly ExecutionOutboxOptions _outboxOptions;
    private readonly ILogger<ExecutionAiEvidenceCollector> _logger;

    public ExecutionAiEvidenceCollector(
        IExecutionHandlerRegistryInspector handlerRegistry,
        IExecutionHealthService health,
        IOptions<ExecutionOutboxOptions> outboxOptions,
        ILogger<ExecutionAiEvidenceCollector> logger)
    {
        _handlerRegistry = handlerRegistry ??
            throw new ArgumentNullException(nameof(handlerRegistry));

        _health = health ??
            throw new ArgumentNullException(nameof(health));

        _outboxOptions = outboxOptions?.Value ??
            throw new ArgumentNullException(nameof(outboxOptions));

        _logger = logger ??
            throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ExecutionAiEvidencePackage> CollectAsync(
        string databaseCode,
        ExecutionOutboxEventDetails details,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(actor);

        if (details.EventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid execution event ID is required.",
                nameof(details));
        }

        var nowUtc = DateTime.UtcNow;
        var occurredUtc = EnsureUtc(details.OccurredAtUtc);
        var lockedUntilUtc = details.LockedUntilUtc.HasValue
            ? EnsureUtc(details.LockedUntilUtc.Value)
            : (DateTime?)null;

        var warnings = new List<string>();

        var registry = _handlerRegistry.Inspect(details.EventType);

        warnings.AddRange(registry.InspectionWarnings);

        ExecutionAiHealthEvidence? healthEvidence = null;

        try
        {
            var snapshot = await _health.CaptureAsync(
                databaseCode.Trim(),
                cancellationToken);

            healthEvidence = new ExecutionAiHealthEvidence
            {
                OverallStatus = snapshot.OverallStatus,
                PendingCommands = snapshot.PendingCommands,
                StaleCommands =
                    snapshot.CommandsOlderThanTenMinutes,
                PendingOutbox = snapshot.OutboxPending,
                RetryOutbox = snapshot.OutboxRetry,
                DeadLetterOutbox = snapshot.OutboxDeadLetter,
                ExpiredEventLeases =
                    snapshot.ExpiredEventLeases,
                ExpiredHandlerLeases =
                    snapshot.ExpiredHandlerLeases,
                WorkflowIntegrityFindings =
                    snapshot.OpenIntegrityIssues,
                FailedNotificationDeliveries =
                    snapshot.FailedNotificationDeliveries,
                CapturedAtUtc = EnsureUtc(snapshot.CapturedAtUtc)
            };
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            warnings.Add(
                "Current execution-platform health could not be " +
                "captured for this assessment.");

            _logger.LogWarning(
                ex,
                "Execution AI health evidence collection failed. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}",
                databaseCode,
                details.EventId);
        }

        var handlers = details.HandlerDeliveries
            .OrderBy(handler => handler.HandlerName)
            .Select(handler => new ExecutionAiHandlerEvidence
            {
                HandlerName = handler.HandlerName,
                Status = handler.DeliveryStatus,
                AttemptCount = handler.AttemptCount,
                StartedAtUtc = ToNullableUtc(
                    handler.StartedAtUtc),
                LastAttemptAtUtc = ToNullableUtc(
                    handler.LastAttemptAtUtc),
                CompletedAtUtc = ToNullableUtc(
                    handler.CompletedAtUtc),
                LockedBy = handler.LockedBy,
                LockedUntilUtc = ToNullableUtc(
                    handler.LockedUntilUtc),
                ErrorCode = handler.LastErrorCode,
                Error = handler.LastError
            })
            .ToArray();

        var operations = details.Operations
            .OrderByDescending(operation =>
                operation.CreatedAtUtc)
            .Select(operation => new ExecutionAiOperationEvidence
            {
                OperationId = operation.OperationId,
                OperationType = operation.OperationType,
                Status = operation.OperationStatus,
                ActorUserId = operation.ActorUserId,
                ReasonCode = operation.ReasonCode,
                Comment = operation.Comment,
                PreviousStatus = operation.PreviousStatus,
                ResultingStatus = operation.ResultingStatus,
                ErrorCode = operation.ErrorCode,
                CreatedAtUtc = EnsureUtc(
                    operation.CreatedAtUtc),
                CompletedAtUtc = ToNullableUtc(
                    operation.CompletedAtUtc)
            })
            .ToArray();

        return new ExecutionAiEvidencePackage
        {
            EventId = details.EventId,
            CommandId = details.CommandId,
            CorrelationId = details.CorrelationId,
            DatabaseCode = databaseCode.Trim(),
            EventType = details.EventType.Trim(),
            EventStatus = details.OutboxStatus.Trim(),
            AggregateType = details.AggregateType.Trim(),
            AggregateId = details.AggregateId.Trim(),
            SchemaVersion = details.SchemaVersion,
            AttemptCount = details.AttemptCount,
            MaximumAttempts = Math.Max(
                1,
                _outboxOptions.MaxAttempts),
            OccurredAtUtc = occurredUtc,
            AvailableAtUtc = EnsureUtc(
                details.AvailableAtUtc),
            LastAttemptAtUtc = ToNullableUtc(
                details.LastAttemptAtUtc),
            EventAgeMinutes = Math.Max(
                0m,
                (decimal)(nowUtc - occurredUtc).TotalMinutes),
            LockedBy = details.LockedBy,
            LockedUntilUtc = lockedUntilUtc,
            HasActiveEventLease =
                lockedUntilUtc.HasValue &&
                lockedUntilUtc.Value > nowUtc,
            HasExpiredEventLease =
                lockedUntilUtc.HasValue &&
                lockedUntilUtc.Value <= nowUtc,
            LastErrorCode = details.LastErrorCode,
            LastError = details.LastError,
            SanitizedPayloadJson = details.PayloadJson,
            IsKnownEventType =
                ExecutionEventCatalog.KnownEventTypes.Contains(
                    details.EventType),
            HandlerRegistry = registry,
            HandlerDeliveries = handlers,
            Operations = operations,
            Health = healthEvidence,
            CollectionWarnings = warnings,
            RequestedByUserId = actor.UserId.Trim(),
            CollectedAtUtc = nowUtc
        };
    }

    private static DateTime? ToNullableUtc(
        DateTime? value) =>
        value.HasValue
            ? EnsureUtc(value.Value)
            : null;

    private static DateTime EnsureUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };
}