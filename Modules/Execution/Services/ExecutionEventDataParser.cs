using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Outbox.Constants;
using SmartHouse.Modules.Execution.Outbox.Exceptions;
using SmartHouse.Modules.Execution.Outbox.Models;
using System.Globalization;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionEventDataParser : IExecutionEventDataParser
{
    private readonly IExecutionIntegrationRepository _repository;

    public ExecutionEventDataParser(
        IExecutionIntegrationRepository repository)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<ExecutionEventData> ParseAsync(
        ExecutionEventEnvelope envelope,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        cancellationToken.ThrowIfCancellationRequested();

        if (envelope.SchemaVersion != 1)
        {
            throw new ExecutionEventPermanentException(
                ExecutionOutboxErrorCodes.UnsupportedSchemaVersion,
                $"Execution event {envelope.EventId:D} uses " +
                $"unsupported schema version " +
                $"{envelope.SchemaVersion}. Stage 8 supports " +
                "schema version 1.");
        }

        if (!ExecutionEventCatalog.KnownEventTypes.Contains(
                envelope.EventType))
        {
            throw new ExecutionEventPermanentException(
                ExecutionIntegrationErrorCodes.UnsupportedEvent,
                $"Execution event type '{envelope.EventType}' " +
                "is not supported by Stage 8.");
        }

        var payload = envelope.Payload;
        var aggregateParts = envelope.AggregateId.Split(
            ':',
            2,
            StringSplitOptions.TrimEntries);

        var projectCode = FirstString(
            payload,
            "ProjectCode",
            "ProjectId",
            "projectcode",
            "projectid");

        if (string.IsNullOrWhiteSpace(projectCode))
        {
            if (aggregateParts.Length == 2)
            {
                projectCode = aggregateParts[0];
            }
            else if (string.Equals(
                         envelope.EventType,
                         "ProjectProgressRecalculated",
                         StringComparison.OrdinalIgnoreCase))
            {
                projectCode =
                    envelope.AggregateId.Trim();
            }
        }

        var taskId = FirstInt(
            payload,
            "TaskId",
            "taskId",
            "taskid");

        if (!taskId.HasValue &&
            aggregateParts.Length == 2 &&
            int.TryParse(
                aggregateParts[1],
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var aggregateTaskId))
        {
            taskId = aggregateTaskId;
        }

        var actorUserId = FirstString(
            payload,
            "PerformedByUserId",
            "RequestedByUserId",
            "ApprovedByUserId",
            "RejectedByUserId",
            "ReopenedByUserId",
            "ReturnedByUserId",
            "SupersededByUserId",
            "UserId");

        var eventData = new ExecutionEventData
        {
            EventId = envelope.EventId,
            CommandId = envelope.CommandId,
            CorrelationId = envelope.CorrelationId,
            DatabaseCode = envelope.DatabaseCode,
            EventType = envelope.EventType.Trim(),
            OccurredAtUtc = EnsureUtc(envelope.OccurredAtUtc),

            ProjectCode = projectCode,
            TaskId = taskId,
            TaskName = FirstString(
                payload,
                "TaskName",
                "taskName"),
            ProjectName = FirstString(
                payload,
                "ProjectName",
                "projectName"),

            RequestNo = FirstString(
                payload,
                "RequestNo",
                "requestNo"),
            WorkflowCode = FirstString(
                payload,
                "WorkflowCode",
                "workflowCode"),
            CurrentRoleCode = FirstString(
                payload,
                "CurrentRoleCode",
                "RoleCode",
                "ApprovedByRole",
                "ApprovedRoleCode",
                "RejectedRoleCode",
                "currentRoleCode"),
            NextRoleCode = FirstString(
                payload,
                "NextRoleCode",
                "nextRoleCode"),

            ActorUserId = actorUserId,
            RequestedByUserId = FirstString(
                payload,
                "RequestedByUserId",
                "requestedByUserId"),
            SubmittedByUserId = FirstString(
                payload,
                "SubmittedByUserId",
                "submittedByUserId"),

            PreviousState = FirstString(
                payload,
                "PreviousState",
                "previousState"),
            CurrentState = FirstString(
                payload,
                "CurrentState",
                "NewState",
                "currentState",
                "newState"),
            PreviousProgress = FirstDecimal(
                payload,
                "PreviousProgress",
                "previousProgress"),
            CurrentProgress = FirstDecimal(
                payload,
                "CurrentProgress",
                "NewProgress",
                "currentProgress",
                "newProgress"),

            Reason = FirstString(
                payload,
                "Reason",
                "StateReason",
                "BlockReason",
                "reason"),
            Comment = FirstString(
                payload,
                "Comment",
                "ResolutionComment",
                "VerificationComment",
                "DecisionComment",
                "comment"),

            Payload = payload
        };

        if (string.IsNullOrWhiteSpace(
                eventData.ProjectCode))
        {
            throw new ExecutionEventPermanentException(
                ExecutionIntegrationErrorCodes.InvalidPayload,
                $"Event {envelope.EventId:D} does not contain " +
                "a project code.");
        }

        if (!string.Equals(
                envelope.EventType,
                "ProjectProgressRecalculated",
                StringComparison.OrdinalIgnoreCase) &&
            !eventData.TaskId.HasValue)
        {
            throw new ExecutionEventPermanentException(
                ExecutionIntegrationErrorCodes.InvalidPayload,
                $"Event {envelope.EventId:D} does not contain " +
                "a task ID.");
        }

        if ((IsReopenEvent(envelope.EventType) ||
             IsCompletionApprovalEvent(envelope.EventType)) &&
            string.IsNullOrWhiteSpace(eventData.RequestNo))
        {
            throw new ExecutionEventPermanentException(
                ExecutionIntegrationErrorCodes.InvalidPayload,
                $"Workflow event {envelope.EventId:D} does not " +
                "contain a request number.");
        }

        return await _repository.EnrichEventDataAsync(
            envelope.DatabaseCode,
            eventData,
            cancellationToken);
    }

    private static string FirstString(
        JsonElement element,
        params string[] names)
    {
        foreach (var name in names)
        {
            if (!TryGetPropertyIgnoreCase(
                    element,
                    name,
                    out var property))
            {
                continue;
            }

            if (property.ValueKind == JsonValueKind.String)
            {
                return property.GetString()?.Trim()
                    ?? string.Empty;
            }

            if (property.ValueKind is
                JsonValueKind.Number or
                JsonValueKind.True or
                JsonValueKind.False)
            {
                return property.ToString().Trim();
            }
        }

        return string.Empty;
    }

    private static int? FirstInt(
        JsonElement element,
        params string[] names)
    {
        var value = FirstString(element, names);

        return int.TryParse(
            value,
            NumberStyles.Integer,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;
    }

    private static decimal? FirstDecimal(
        JsonElement element,
        params string[] names)
    {
        var value = FirstString(element, names);

        return decimal.TryParse(
            value,
            NumberStyles.Any,
            CultureInfo.InvariantCulture,
            out var parsed)
            ? parsed
            : null;
    }

    private static bool TryGetPropertyIgnoreCase(
        JsonElement element,
        string name,
        out JsonElement value)
    {
        if (element.ValueKind == JsonValueKind.Object)
        {
            foreach (var property in element.EnumerateObject())
            {
                if (string.Equals(
                        property.Name,
                        name,
                        StringComparison.OrdinalIgnoreCase))
                {
                    value = property.Value;
                    return true;
                }
            }
        }

        value = default;
        return false;
    }

    private static bool IsReopenEvent(
        string eventType)
    {
        return eventType is
            "TaskReopenRequested" or
            "TaskReopenApprovalAdvanced" or
            "TaskReopenRejected" or
            "TaskReopenSuperseded" or
            "TaskReopened";
    }

    private static bool IsCompletionApprovalEvent(
        string eventType)
    {
        return eventType is
            "TaskCompletionApprovalAdvanced" or
            "TaskCompletionApprovalSuperseded";
    }

    private static DateTime EnsureUtc(
        DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };
}
