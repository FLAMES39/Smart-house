using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Services;

namespace SmartHouse.Modules.Execution.Application.Services;

public sealed class Stage12OperationsGateway
    : IStage12OperationsGateway
{
    private const int MinimumCommentLength = 10;
    private const int MaximumCommentLength = 2000;
    private readonly IExecutionAiCopilotService _copilot;
    private static class ReasonCodes
    {
        public const string DeadLetterRecovery = "DeadLetterRecovery";
        public const string HandlerReplay = "HandlerReplay";
        public const string AdministrativeIgnore = "AdministrativeIgnore";
        public const string ExpiredLeaseRecovery = "ExpiredLeaseRecovery";
    }

    private readonly IExecutionHealthService _health;
    private readonly IExecutionOutboxOperationsService _operations;
    private readonly IExecutionOutboxOperationsQueryService _queries;
    private readonly IExecutionOutboxOperationsAccessEvaluator _access;
    private readonly ICurrentExecutionActor _currentActor;
    private readonly ILogger<Stage12OperationsGateway> _logger;

    public Stage12OperationsGateway(
        IExecutionHealthService health,IExecutionAiCopilotService copilot,
        IExecutionOutboxOperationsService operations,
        IExecutionOutboxOperationsQueryService queries,
        IExecutionOutboxOperationsAccessEvaluator access,
        ICurrentExecutionActor currentActor,
        ILogger<Stage12OperationsGateway> logger)
    {
        _health = health
            ?? throw new ArgumentNullException(nameof(health));
        _operations = operations
            ?? throw new ArgumentNullException(nameof(operations));
        _queries = queries
            ?? throw new ArgumentNullException(nameof(queries));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
        _currentActor = currentActor
            ?? throw new ArgumentNullException(nameof(currentActor));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
        _copilot = copilot
           ?? throw new ArgumentNullException(nameof(copilot));

    }

    public async Task<OperationHealthSnapshot> GetHealthAsync(
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentActor.GetAsync(cancellationToken);
        var operationActor = MapActor(actor);

        var canView = await _access.HasPermissionAsync(
            actor.DatabaseCode,
            operationActor,
            ExecutionOutboxOperationsPermissions.View,
            cancellationToken);

        if (!canView)
        {
            throw new UnauthorizedAccessException(
                "Execution operations view permission is required.");
        }

        var snapshot = await _health.CaptureAsync(
            actor.DatabaseCode,
            cancellationToken);

        return new OperationHealthSnapshot
        {
            SnapshotId = snapshot.SnapshotId,
            OverallStatus = snapshot.OverallStatus,
            PendingCommands = snapshot.PendingCommands,
            StaleCommands = snapshot.CommandsOlderThanTenMinutes,
            PendingOutbox = snapshot.OutboxPending,
            RetryOutbox = snapshot.OutboxRetry,
            DeadLetterOutbox = snapshot.OutboxDeadLetter,
            ExpiredEventLeases = snapshot.ExpiredEventLeases,
            ExpiredHandlerLeases = snapshot.ExpiredHandlerLeases,
            ActiveSlaInstances = snapshot.ActiveSlaInstances,
            ActiveSlaBreaches = snapshot.BreachedSlaInstances,
            WorkflowIntegrityFindings = snapshot.OpenIntegrityIssues,
            FailedNotificationDeliveries =
                snapshot.FailedNotificationDeliveries,
            OldestPendingOutboxUtc = snapshot.OldestPendingOutboxUtc,
            CapturedAtUtc = snapshot.CapturedAtUtc
        };
    }
    public async Task<ExecutionRemediationAssessment>
        GetRemediationAssessmentAsync(
            Guid eventId,
            bool forceRefresh = false,
            CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "An execution event ID is required.",
                nameof(eventId));
        }

        var actor = await _currentActor.GetAsync(
            cancellationToken);

        var operationActor = MapActor(actor);

        var canView = await _access.HasPermissionAsync(
            actor.DatabaseCode,
            operationActor,
            ExecutionOutboxOperationsPermissions.View,
            cancellationToken);

        if (!canView)
        {
            throw new UnauthorizedAccessException(
                "Execution operations view permission is required.");
        }

        var details = await _queries.GetEventAsync(
            actor.DatabaseCode,
            eventId,
            operationActor,
            cancellationToken);

        if (details is null)
        {
            throw new KeyNotFoundException(
                $"Execution event '{eventId:D}' was not found.");
        }

        var assessment = await _copilot.GetAssessmentAsync(
            actor.DatabaseCode,
            details,
            operationActor,
            forceRefresh,
            cancellationToken);

        _logger.LogInformation(
            "Execution remediation assessment loaded. " +
            "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
            "AssessmentId: {AssessmentId}, Source: {Source}, " +
            "Status: {AssessmentStatus}, Confidence: {Confidence}",
            actor.DatabaseCode,
            eventId,
            assessment.AssessmentId,
            assessment.AssessmentSource,
            assessment.AssessmentStatus,
            assessment.ConfidenceScore);

        return assessment;
    }

    public async Task<OperationEventPage> SearchEventsAsync(
        OperationEventSearch search,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(search);

        if (search.PageNumber < 1)
        {
            throw new ArgumentOutOfRangeException(
                nameof(search),
                "Page number must be at least 1.");
        }

        if (search.PageSize is < 1 or > 200)
        {
            throw new ArgumentOutOfRangeException(
                nameof(search),
                "Page size must be between 1 and 200.");
        }

        if (search.OccurredFromUtc.HasValue &&
            search.OccurredToUtc.HasValue &&
            search.OccurredFromUtc > search.OccurredToUtc)
        {
            throw new ArgumentException(
                "The event start date cannot be after the end date.",
                nameof(search));
        }

        var actor = await _currentActor.GetAsync(cancellationToken);
        var page = await _queries.SearchAsync(
            actor.DatabaseCode,
            new ExecutionOutboxOperationsFilter
            {
                Status = NormalizeOptional(search.Status),
                EventType = NormalizeOptional(search.EventType),
                AggregateType = NormalizeOptional(search.AggregateType),
                AggregateId = NormalizeOptional(search.AggregateId),
                CorrelationId = search.CorrelationId,
                OccurredFromUtc = search.OccurredFromUtc.HasValue
                    ? EnsureUtc(search.OccurredFromUtc.Value)
                    : null,
                OccurredToUtc = search.OccurredToUtc.HasValue
                    ? EnsureUtc(search.OccurredToUtc.Value)
                    : null,
                PageNumber = search.PageNumber,
                PageSize = search.PageSize
            },
            MapActor(actor),
            cancellationToken);

        return new OperationEventPage
        {
            Items = page.Items.Select(MapEvent).ToArray(),
            PageNumber = page.PageNumber,
            PageSize = page.PageSize,
            TotalCount = page.TotalCount
        };
    }

    public async Task<OperationEventDetails?> GetEventAsync(
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "An execution event ID is required.",
                nameof(eventId));
        }

        var actor = await _currentActor.GetAsync(cancellationToken);
        var details = await _queries.GetEventAsync(
            actor.DatabaseCode,
            eventId,
            MapActor(actor),
            cancellationToken);

        return details is null ? null : MapDetails(details);
    }

    public Task<CommandFeedback> RequeueDeadLetterAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            eventId,
            comment,
            commandId,
            ReasonCodes.DeadLetterRecovery,
            (databaseCode, actor, normalizedComment) =>
                new RequeueDeadLetterEventCommand
                {
                    OperationId = commandId,
                    DatabaseCode = databaseCode,
                    EventId = eventId,
                    ReasonCode = ReasonCodes.DeadLetterRecovery,
                    Comment = normalizedComment,
                    Actor = actor,
                    ResetNonCompletedHandlers = true
                },
            (command, token) =>
                _operations.RequeueDeadLetterAsync(
                    (RequeueDeadLetterEventCommand)command,
                    token),
            cancellationToken);

    public Task<CommandFeedback> ReplayHandlerAsync(
        Guid eventId,
        string handlerCode,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(handlerCode))
        {
            return Task.FromResult(
                CommandFeedback.Failure(
                    "InvalidCommand",
                    "A handler code is required."));
        }

        var normalizedHandlerCode = handlerCode.Trim();

        return ExecuteAsync(
            eventId,
            comment,
            commandId,
            ReasonCodes.HandlerReplay,
            (databaseCode, actor, normalizedComment) =>
                new ReplayExecutionHandlerCommand
                {
                    OperationId = commandId,
                    DatabaseCode = databaseCode,
                    EventId = eventId,
                    ReasonCode = ReasonCodes.HandlerReplay,
                    Comment = normalizedComment,
                    Actor = actor,
                    HandlerName = normalizedHandlerCode
                },
            (command, token) =>
                _operations.ReplayHandlerAsync(
                    (ReplayExecutionHandlerCommand)command,
                    token),
            cancellationToken);
    }

    public Task<CommandFeedback> IgnoreEventAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            eventId,
            comment,
            commandId,
            ReasonCodes.AdministrativeIgnore,
            (databaseCode, actor, normalizedComment) =>
                new IgnoreExecutionOutboxEventCommand
                {
                    OperationId = commandId,
                    DatabaseCode = databaseCode,
                    EventId = eventId,
                    ReasonCode = ReasonCodes.AdministrativeIgnore,
                    Comment = normalizedComment,
                    Actor = actor
                },
            (command, token) =>
                _operations.IgnoreEventAsync(
                    (IgnoreExecutionOutboxEventCommand)command,
                    token),
            cancellationToken);

    public Task<CommandFeedback> ReleaseExpiredLeaseAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            eventId,
            comment,
            commandId,
            ReasonCodes.ExpiredLeaseRecovery,
            (databaseCode, actor, normalizedComment) =>
                new ReleaseExecutionOutboxLeaseCommand
                {
                    OperationId = commandId,
                    DatabaseCode = databaseCode,
                    EventId = eventId,
                    ReasonCode = ReasonCodes.ExpiredLeaseRecovery,
                    Comment = normalizedComment,
                    Actor = actor
                },
            (command, token) =>
                _operations.ReleaseExpiredLeaseAsync(
                    (ReleaseExecutionOutboxLeaseCommand)command,
                    token),
            cancellationToken);

    private async Task<CommandFeedback> ExecuteAsync(
        Guid eventId,
        string comment,
        Guid commandId,
        string reasonCode,
        Func<string, ExecutionOutboxOperationsActor, string,
            ExecutionOutboxOperationCommand> commandFactory,
        Func<ExecutionOutboxOperationCommand, CancellationToken,
            Task<ExecutionOutboxOperationResult>> operation,
        CancellationToken cancellationToken)
    {
        var validation = ValidateOperation(
            eventId,
            comment,
            commandId);

        if (validation is not null)
            return validation;

        var actor = await _currentActor.GetAsync(cancellationToken);
        var operationActor = MapActor(actor);
        var normalizedComment = comment.Trim();

        var command = commandFactory(
            actor.DatabaseCode,
            operationActor,
            normalizedComment);

        var result = await operation(command, cancellationToken);

        _logger.LogInformation(
            "Stage 12 outbox operation completed. DatabaseCode: {DatabaseCode}, OperationId: {OperationId}, EventId: {EventId}, ReasonCode: {ReasonCode}, ResultCode: {ResultCode}, Succeeded: {Succeeded}, ActorUserId: {ActorUserId}",
            actor.DatabaseCode,
            commandId,
            eventId,
            reasonCode,
            result.ResultCode,
            result.Succeeded,
            actor.UserId);

        return result.Succeeded
            ? CommandFeedback.Success(
                string.IsNullOrWhiteSpace(result.ResultCode)
                    ? "Succeeded"
                    : result.ResultCode,
                string.IsNullOrWhiteSpace(result.Message)
                    ? "The execution outbox operation completed successfully."
                    : result.Message)
            : CommandFeedback.Failure(
                string.IsNullOrWhiteSpace(result.ResultCode)
                    ? "OperationFailed"
                    : result.ResultCode,
                string.IsNullOrWhiteSpace(result.Message)
                    ? "The execution outbox operation did not complete."
                    : result.Message);
    }

    private static CommandFeedback? ValidateOperation(
        Guid eventId,
        string comment,
        Guid commandId)
    {
        if (eventId == Guid.Empty)
        {
            return CommandFeedback.Failure(
                "InvalidCommand",
                "An execution event ID is required.");
        }

        if (commandId == Guid.Empty)
        {
            return CommandFeedback.Failure(
                "InvalidCommand",
                "An operation ID is required.");
        }

        var normalizedComment = comment?.Trim() ?? string.Empty;

        if (normalizedComment.Length < MinimumCommentLength)
        {
            return CommandFeedback.Failure(
                "CommentRequired",
                $"Enter an operational justification of at least " +
                $"{MinimumCommentLength} characters.");
        }

        if (normalizedComment.Length > MaximumCommentLength)
        {
            return CommandFeedback.Failure(
                "CommentTooLong",
                $"The operational justification cannot exceed " +
                $"{MaximumCommentLength} characters.");
        }

        return null;
    }


    private static OperationEventRow MapEvent(
        ExecutionOutboxOperationsListItem item) =>
        new()
        {
            AutoNumber = item.AutoNumber,
            EventId = item.EventId,
            CommandId = item.CommandId,
            CorrelationId = item.CorrelationId,
            AggregateType = item.AggregateType,
            AggregateId = item.AggregateId,
            EventType = item.EventType,
            Status = item.OutboxStatus,
            AttemptCount = item.AttemptCount,
            OccurredAtUtc = EnsureUtc(item.OccurredAtUtc),
            AvailableAtUtc = EnsureUtc(item.AvailableAtUtc),
            LockedUntilUtc = item.LockedUntilUtc.HasValue
                ? EnsureUtc(item.LockedUntilUtc.Value)
                : null,
            LastErrorCode = item.LastErrorCode,
            LastError = item.LastError
        };

    private static OperationEventDetails MapDetails(
        ExecutionOutboxEventDetails details) =>
        new()
        {
            AutoNumber = details.AutoNumber,
            EventId = details.EventId,
            CommandId = details.CommandId,
            CorrelationId = details.CorrelationId,
            AggregateType = details.AggregateType,
            AggregateId = details.AggregateId,
            EventType = details.EventType,
            SchemaVersion = details.SchemaVersion,
            PayloadJson = details.PayloadJson,
            Status = details.OutboxStatus,
            AttemptCount = details.AttemptCount,
            OccurredAtUtc = EnsureUtc(details.OccurredAtUtc),
            AvailableAtUtc = EnsureUtc(details.AvailableAtUtc),
            LastAttemptAtUtc = details.LastAttemptAtUtc.HasValue
                ? EnsureUtc(details.LastAttemptAtUtc.Value)
                : null,
            PublishedAtUtc = details.PublishedAtUtc.HasValue
                ? EnsureUtc(details.PublishedAtUtc.Value)
                : null,
            DeadLetteredAtUtc = details.DeadLetteredAtUtc.HasValue
                ? EnsureUtc(details.DeadLetteredAtUtc.Value)
                : null,
            LockedBy = details.LockedBy,
            LockedUntilUtc = details.LockedUntilUtc.HasValue
                ? EnsureUtc(details.LockedUntilUtc.Value)
                : null,
            LastErrorCode = details.LastErrorCode,
            LastError = details.LastError,
            Handlers = details.HandlerDeliveries
                .Select(MapHandler)
                .ToArray(),
            Operations = details.Operations
                .Select(MapAudit)
                .ToArray()
        };

    private static OperationHandlerRow MapHandler(
        ExecutionHandlerDeliveryDetails handler) =>
        new()
        {
            HandlerName = handler.HandlerName,
            Status = handler.DeliveryStatus,
            AttemptCount = handler.AttemptCount,
            StartedAtUtc = handler.StartedAtUtc.HasValue
                ? EnsureUtc(handler.StartedAtUtc.Value)
                : null,
            LastAttemptAtUtc = handler.LastAttemptAtUtc.HasValue
                ? EnsureUtc(handler.LastAttemptAtUtc.Value)
                : null,
            CompletedAtUtc = handler.CompletedAtUtc.HasValue
                ? EnsureUtc(handler.CompletedAtUtc.Value)
                : null,
            LockedBy = handler.LockedBy,
            LockedUntilUtc = handler.LockedUntilUtc.HasValue
                ? EnsureUtc(handler.LockedUntilUtc.Value)
                : null,
            LastErrorCode = handler.LastErrorCode,
            LastError = handler.LastError
        };

    private static OperationAuditRow MapAudit(
        ExecutionOutboxOperationAuditItem item) =>
        new()
        {
            OperationId = item.OperationId,
            OperationType = item.OperationType,
            Status = item.OperationStatus,
            ActorUserId = item.ActorUserId,
            ReasonCode = item.ReasonCode,
            Comment = item.Comment,
            PreviousStatus = item.PreviousStatus,
            ResultingStatus = item.ResultingStatus,
            ErrorCode = item.ErrorCode,
            Error = item.Error,
            CreatedAtUtc = EnsureUtc(item.CreatedAtUtc),
            CompletedAtUtc = item.CompletedAtUtc.HasValue
                ? EnsureUtc(item.CompletedAtUtc.Value)
                : null
        };

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();

    private static DateTime EnsureUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private static ExecutionOutboxOperationsActor MapActor(
        ExecutionActor actor) =>
        new()
        {
            UserId = actor.UserId,
            DisplayName = actor.DisplayName
        };
}
