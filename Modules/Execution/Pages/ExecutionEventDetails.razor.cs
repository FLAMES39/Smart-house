using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using Microsoft.JSInterop;
using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Security;
using Syncfusion.Blazor.Grids;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class ExecutionEventDetailsBase : ComponentBase, IAsyncDisposable
{
    protected const int MinimumCommentLength = 10;
    protected const int MaximumCommentLength = 2000;

    private readonly CancellationTokenSource _lifetime = new();

    private bool _disposed;
    private bool _loading;
    [Inject]
    protected IExecutionEventCopilotService EventCopilotService{get;set;} = default!;
    [Inject]
    protected IStage12OperationsGateway Gateway { get; set; } = default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService { get; set; } =
        default!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    [Inject]
    protected IJSRuntime JavaScript { get; set; } = default!;

    [Inject]
    protected ILogger<ExecutionEventDetailsBase> Logger { get; set; } =
        default!;

    [Parameter]
    public Guid EventId { get; set; }

    [SupplyParameterFromQuery(Name = "returnUrl")]
    public string? ReturnUrl { get; set; }

    protected WorkspaceLoadState LoadState { get; set; } =
        WorkspaceLoadState.Initial;

    protected WorkspaceError? Error { get; set; }

    protected CommandFeedback? Feedback { get; set; }

    protected ExecutionWorkspaceAccess Access { get; set; } = new();

    protected OperationEventRow? Event { get; set; }

    protected OperationEventDetails? Details { get; set; }

    protected OperationHandlerRow? SelectedHandler { get; set; }

    protected string OperationComment { get; set; } = string.Empty;

    protected bool OperationConfirmed { get; set; }

    protected bool Busy { get; set; }

    protected bool IsWorkspaceBusy => Busy || _loading;

    protected int OperationCommentCount =>
        OperationComment?.Length ?? 0;

    protected bool HasOperationalJustification =>
        OperationComment.Trim().Length is
            >= MinimumCommentLength and <= MaximumCommentLength;

    protected bool CanPrepareOperation =>
        Access.CanApprove &&
        Event is not null &&
        HasStateEligibleOperation &&
        !IsWorkspaceBusy;

    protected ExecutionRemediationAssessment?RemediationAssessment{ get; set; }
    public const int MaximumCopilotQuestionLength = 2000;
    public const int MaximumCopilotConversationTurns = 30;

    private Guid _copilotConversationEventId;

    protected bool CopilotOpen { get; set; }

    protected bool CopilotBusy { get; set; }

    protected string CopilotQuestion { get; set; } = string.Empty;

    protected string? CopilotError { get; set; }

    protected List<ExecutionEventCopilotTurn> CopilotMessages
    {
        get;
    } = new();

    protected int CopilotQuestionCount =>
        CopilotQuestion?.Length ?? 0;

    protected bool CanSendCopilotQuestion =>
        Details is not null &&
        !CopilotBusy &&
        !string.IsNullOrWhiteSpace(CopilotQuestion) &&
        CopilotQuestion.Trim().Length <=
            MaximumCopilotQuestionLength;

    protected IReadOnlyList<string> CopilotSuggestedQuestions
    {
        get
        {
            var questions = new List<string>
        {
            $"Why is this event in {StatusLabel(EventStatus)}?",
            "What should I verify before taking any action?",
            "Explain the current event evidence in simple terms.",
            "What information is missing for a safe decision?"
        };

            if (HasActualError)
            {
                questions.Insert(
                    1,
                    "Explain the latest error and its operational impact.");
            }

            if (Details?.Handlers.Count > 0)
            {
                questions.Add(
                    "What does the handler delivery history indicate?");
            }

            return questions
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .Take(5)
                .ToArray();
        }
    }
    protected bool RemediationRefreshing { get; set; }

    protected IReadOnlyList<ExecutionRemediationRecommendation>
        SafeRecommendations =>
        RemediationAssessment?.Recommendations ??
        Array.Empty<ExecutionRemediationRecommendation>();

    protected string RemediationSourceLabel =>
        RemediationAssessment?.AssessmentSource switch
        {
            ExecutionAiProviderCodes.Gemini =>
                "AI + policy validated",

            ExecutionAiProviderCodes.DeterministicFallback =>
                "Policy fallback",

            _ => "Evidence analysis"
        };

    protected string RemediationConfidenceLabel =>
        RemediationAssessment is null
            ? "Not assessed"
            : $"{RemediationAssessment.ConfidenceLevel} " +
              $"({RemediationAssessment.ConfidenceScore:P0})";

    protected string RemediationStatusCss =>
        RemediationAssessment?.ConfidenceLevel switch
        {
            ExecutionAiConfidenceLevels.High =>
                "execution-ai-confidence-high",

            ExecutionAiConfidenceLevels.Moderate =>
                "execution-ai-confidence-moderate",

            ExecutionAiConfidenceLevels.Low =>
                "execution-ai-confidence-low",

            _ => "execution-ai-confidence-insufficient"
        };

    protected bool StateAllowsRequeue =>
        Event is not null &&
        StatusEquals(Event.Status, "DeadLetter") &&
        !HasActiveEventLease;

    protected bool StateAllowsIgnore =>
        Event is not null &&
        (
            StatusEquals(Event.Status, "DeadLetter") ||
            StatusEquals(Event.Status, "Retry")
        ) &&
        !HasActiveEventLease;

    protected bool StateAllowsReleaseLease =>
        Event is not null &&
        StatusEquals(Event.Status, "Processing") &&
        Event.LockedUntilUtc.HasValue &&
        Event.LockedUntilUtc.Value <= DateTime.UtcNow;

    protected bool HasReplayCandidate =>
        Event is not null &&
        (
            StatusEquals(Event.Status, "DeadLetter") ||
            StatusEquals(Event.Status, "Retry")
        ) &&
        Details?.Handlers.Any(IsReplayEligibleHandler) == true;

    protected bool StateAllowsSelectedHandlerReplay =>
        HasReplayCandidate &&
        SelectedHandler is not null &&
        IsReplayEligibleHandler(SelectedHandler);

    protected bool HasStateEligibleOperation =>
        StateAllowsRequeue ||
        StateAllowsIgnore ||
        StateAllowsReleaseLease ||
        HasReplayCandidate;

    /*
     * These are final command guards. Every operation requires:
     *
     * 1. Governance permission.
     * 2. An eligible event and handler state.
     * 3. No operation currently running.
     * 4. A valid justification.
     * 5. Explicit operator confirmation.
     */

    protected bool CanRunOperation =>
        Access.CanApprove &&
        Event is not null &&
        !IsWorkspaceBusy &&
        HasOperationalJustification &&
        OperationConfirmed;

    protected bool CanRequeue =>
        CanRunOperation &&
        StateAllowsRequeue;

    protected bool CanReplayHandler =>
        CanRunOperation &&
        StateAllowsSelectedHandlerReplay;

    protected bool CanReleaseLease =>
        CanRunOperation &&
        StateAllowsReleaseLease;

    protected bool CanIgnore =>
        CanRunOperation &&
        StateAllowsIgnore;

    protected bool HasActiveEventLease =>
        Event?.LockedUntilUtc is { } lockedUntilUtc &&
        lockedUntilUtc > DateTime.UtcNow;

    protected bool HasActualError =>
        Details is not null &&
        (
            !string.IsNullOrWhiteSpace(Details.LastErrorCode) ||
            !string.IsNullOrWhiteSpace(Details.LastError)
        );

    protected bool IsTerminalReadOnly =>
        StatusEquals(EventStatus, "Published") ||
        StatusEquals(EventStatus, "Processed") ||
        StatusEquals(EventStatus, "Completed") ||
        StatusEquals(EventStatus, "Ignored");

    protected string EventName =>
        Event?.EventType ?? "Execution event";

    protected string EventStatus =>
        Event?.Status ?? "Unknown";

    protected string CurrentHandlerText =>
        Details?.Handlers.FirstOrDefault(handler =>
            StatusEquals(handler.Status, "Processing"))?.HandlerName
        ??
        Details?.Handlers.FirstOrDefault(handler =>
            StatusEquals(handler.Status, "Retry") ||
            StatusEquals(handler.Status, "Failed") ||
            StatusEquals(handler.Status, "DeadLetter"))?.HandlerName
        ??
        Details?.Handlers.FirstOrDefault()?.HandlerName
        ??
        "—";

    protected string OccurredText =>
        Event is null
            ? "—"
            : Event.OccurredAtUtc
                .ToLocalTime()
                .ToString("dd MMM yyyy HH:mm:ss");

    protected string OccurredRelativeText =>
        Event is null
            ? string.Empty
            : $"({FormatRelativeTime(Event.OccurredAtUtc)})";

    protected string RequeueActionCss =>
        BuildActionCardCss(CanRequeue, "primary");

    protected string ReplayActionCss =>
        BuildActionCardCss(CanReplayHandler);

    protected string ReleaseActionCss =>
        BuildActionCardCss(CanReleaseLease);

    protected string IgnoreActionCss =>
        BuildActionCardCss(CanIgnore, "danger");

    protected string OperationReadinessText
    {
        get
        {
            if (!Access.CanApprove)
            {
                return
                    "You do not have permission to perform operational actions.";
            }

            if (IsTerminalReadOnly)
            {
                return
                    "This event is read-only and has no available remediation.";
            }

            if (!HasStateEligibleOperation)
            {
                return
                    "No controlled operation is valid for the current state.";
            }

            if (!HasOperationalJustification)
            {
                return
                    $"Enter a justification between " +
                    $"{MinimumCommentLength} and " +
                    $"{MaximumCommentLength} characters.";
            }

            if (!OperationConfirmed)
            {
                return
                    "Confirm that the event evidence and impact were reviewed.";
            }

            if (HasReplayCandidate &&
                SelectedHandler is null &&
                !StateAllowsRequeue &&
                !StateAllowsIgnore &&
                !StateAllowsReleaseLease)
            {
                return
                    "Select an eligible failed or retrying handler.";
            }

            return "Operational requirements are complete.";
        }
    }

    protected string EventStateExplanation =>
        EventStatus.Trim().ToLowerInvariant() switch
        {
            "deadletter" =>
                "Automatic delivery reached a terminal failure state. " +
                "An authorized operator must review the captured error, " +
                "handler evidence, and business impact before deciding " +
                "whether to requeue or ignore the event.",

            "retry" =>
                "The event remains eligible for another automatic delivery " +
                "attempt. Manual replay is restricted to a failed, retrying, " +
                "or dead-letter handler.",

            "processing" when StateAllowsReleaseLease =>
                "The event is still marked as processing, but its lease has " +
                "expired. The lease may be released after confirming that no " +
                "active worker still owns the operation.",

            "processing" =>
                "The event currently has an active processing lease. Manual " +
                "release is disabled while the lease remains valid.",

            "pending" =>
                "The event is waiting for the dispatcher. Pending events are " +
                "not manually actioned from this workspace.",

            "published" =>
                "The event completed outbound processing and is retained as " +
                "an immutable audit record.",

            "processed" =>
                "The event completed processing successfully and requires " +
                "no remediation.",

            "completed" =>
                "The event completed processing successfully and requires " +
                "no remediation.",

            "ignored" =>
                "An authorized operator marked this event as ignored. It is " +
                "retained for audit and cannot be actioned again.",

            _ =>
                "The event state does not currently expose a controlled " +
                "manual operation. Review its evidence and audit history."
        };

    protected string SelectedEventActionHint
    {
        get
        {
            if (!Access.CanApprove)
            {
                return
                    "You can review this event, but operational actions " +
                    "require additional permission.";
            }

            return EventStatus.Trim().ToLowerInvariant() switch
            {
                "deadletter" =>
                    "Review the actual failure and handler evidence before " +
                    "requeueing or ignoring the event.",

                "retry" when HasReplayCandidate =>
                    "Select an eligible failed or retrying handler, then " +
                    "complete the operational justification.",

                "retry" =>
                    "This retry event has no handler currently eligible for " +
                    "manual replay.",

                "processing" when StateAllowsReleaseLease =>
                    "The processing lease has expired and may be released " +
                    "after operational confirmation.",

                "processing" =>
                    "The current lease is active. No manual release is " +
                    "permitted.",

                "pending" =>
                    "Pending events are dispatcher-controlled and require no " +
                    "manual action.",

                "published" =>
                    "Published events are read-only and require no " +
                    "operational action.",

                "processed" =>
                    "Processed events are read-only and require no " +
                    "operational action.",

                "completed" =>
                    "Completed events are read-only and require no " +
                    "operational action.",

                "ignored" =>
                    "Ignored events remain available for audit but cannot be " +
                    "actioned again.",

                _ =>
                    "No controlled operation is valid for the current event " +
                    "state."
            };
        }
    }


    protected IReadOnlyList<EventTimelineItem> Timeline =>
        BuildTimeline();

    protected override Task OnParametersSetAsync() =>
        ReloadAsync();
    protected async Task RefreshRemediationAssessmentAsync()
    {
        if (_disposed ||
            _loading ||
            RemediationRefreshing ||
            EventId == Guid.Empty)
        {
            return;
        }

        RemediationRefreshing = true;
        Feedback = null;

        try
        {
            RemediationAssessment =
                await Gateway.GetRemediationAssessmentAsync(
                    EventId,
                    forceRefresh: true,
                    _lifetime.Token);
        }
        catch (UnauthorizedAccessException ex)
        {
            Feedback = CommandFeedback.Failure(
                "AccessDenied",
                ex.Message);

            Logger.LogWarning(
                ex,
                "Execution AI assessment refresh was denied. " +
                "EventId: {EventId}",
                EventId);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the refresh.
        }
        catch (Exception ex)
        {
            Feedback = CommandFeedback.Failure(
                "ExecutionAiRefreshFailed",
                "The remediation assessment could not be refreshed. " +
                "The current policy-controlled guidance remains visible.");

            Logger.LogError(
                ex,
                "Execution AI assessment refresh failed. " +
                "EventId: {EventId}",
                EventId);
        }
        finally
        {
            RemediationRefreshing = false;

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }
    }
    //protected async Task ReloadAsync()
    //{
    //    if (_disposed ||
    //        _loading ||
    //        EventId == Guid.Empty)
    //    {
    //        return;
    //    }

    //    _loading = true;
    //    Error = null;
    //    Feedback = null;
    //    LoadState = WorkspaceLoadState.Loading;

    //    try
    //    {
    //        var cancellationToken = _lifetime.Token;

    //        Access = await AccessService.GetAsync(cancellationToken);

    //        if (!Access.CanReadWorkspace)
    //        {
    //            ResetWorkspace();
    //            LoadState = WorkspaceLoadState.Unauthorized;
    //            return;
    //        }
    //        var detailsTask = Gateway.GetEventAsync(
    //            EventId,
    //            cancellationToken);

    //        var eventsTask = Gateway.SearchEventsAsync(
    //            new OperationEventSearch
    //            {
    //                PageNumber = 1,
    //                PageSize = 200
    //            },
    //            cancellationToken);

    //        var remediationTask =
    //            Gateway.GetRemediationAssessmentAsync(
    //                EventId,
    //                forceRefresh: false,
    //                cancellationToken);

    //        await Task.WhenAll(
    //            detailsTask,
    //            eventsTask,
    //            remediationTask);

    //        //Details = await detailsTask;
    //        RemediationAssessment = await remediationTask;

    //        Event = (await eventsTask)
    //            .Items
    //            .FirstOrDefault(row =>
    //                row.EventId == EventId);

    //        if (Details is null ||
    //            Event is null)
    //        {
    //            ResetWorkspace();

    //            Error = new WorkspaceError(
    //                "Execution event not found",
    //                "The requested execution event does not exist or is " +
    //                "not visible to the current operational workspace.",
    //                "EventNotFound");

    //            LoadState = WorkspaceLoadState.Error;
    //            return;
    //        }

    //        SelectDefaultHandler();

    //        LoadState = WorkspaceLoadState.Ready;
    //    }
    //    catch (UnauthorizedAccessException ex)
    //    {
    //        ResetWorkspace();

    //        Error = new WorkspaceError(
    //            "Execution event access denied",
    //            ex.Message,
    //            "AccessDenied");

    //        LoadState = WorkspaceLoadState.Unauthorized;

    //        Logger.LogWarning(
    //            ex,
    //            "Execution event access was denied. EventId: {EventId}",
    //            EventId);
    //    }
    //    catch (OperationCanceledException)
    //        when (_lifetime.IsCancellationRequested)
    //    {
    //        // Component disposal cancelled the pending load.
    //    }
    //    catch (Exception ex)
    //    {
    //        ResetWorkspace();

    //        Error = new WorkspaceError(
    //            "Execution event failed",
    //            "The event workspace could not be loaded. Review the " +
    //            "server logs for the complete failure details.",
    //            "UnexpectedFailure");

    //        LoadState = WorkspaceLoadState.Error;

    //        Logger.LogError(
    //            ex,
    //            "Failed to load execution event details. " +
    //            "EventId: {EventId}",
    //            EventId);
    //    }
    //    finally
    //    {
    //        _loading = false;

    //        if (!_disposed)
    //        {
    //            await InvokeAsync(StateHasChanged);
    //        }
    //    }
    //}
    private static OperationEventRow MapEventFromDetails(OperationEventDetails details)
    {
        ArgumentNullException.ThrowIfNull(details);

        return new OperationEventRow
        {
            AutoNumber = details.AutoNumber,
            EventId = details.EventId,
            CommandId = details.CommandId,
            CorrelationId = details.CorrelationId,
            AggregateType = details.AggregateType,
            AggregateId = details.AggregateId,
            EventType = details.EventType,
            Status = details.Status,
            AttemptCount = details.AttemptCount,
            OccurredAtUtc = details.OccurredAtUtc,
            AvailableAtUtc = details.AvailableAtUtc,
            LockedUntilUtc = details.LockedUntilUtc,
            LastErrorCode = details.LastErrorCode,
            LastError = details.LastError
        };
    }
    private async Task LoadRemediationAssessmentSafelyAsync(
    bool forceRefresh,
    CancellationToken cancellationToken)
    {
        try
        {
            RemediationAssessment =
                await Gateway.GetRemediationAssessmentAsync(
                    EventId,
                    forceRefresh,
                    cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            RemediationAssessment = null;

            Logger.LogWarning(
                ex,
                "The execution remediation assessment could not be loaded. " +
                "The core event workspace remains available. " +
                "EventId: {EventId}",
                EventId);
        }
    }


    protected sealed record RemediationDisplayField(
    string Label,
    string Value,
    int DisplayOrder);

    protected static IReadOnlyList<RemediationDisplayField>
        GetInvestigationStepFields(object? step)
    {
        if (step is null)
        {
            return Array.Empty<RemediationDisplayField>();
        }

        if (step is string text)
        {
            var normalizedText = text.Trim();

            return string.IsNullOrWhiteSpace(normalizedText)
                ? Array.Empty<RemediationDisplayField>()
                : new[]
                {
                new RemediationDisplayField(
                    "Instruction",
                    normalizedText,
                    10)
                };
        }

        var result =
            new List<RemediationDisplayField>();

        var properties = step
            .GetType()
            .GetProperties(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public);

        foreach (var property in properties)
        {
            if (!property.CanRead ||
                property.GetIndexParameters().Length != 0 ||
                ShouldHideInvestigationProperty(property.Name))
            {
                continue;
            }

            object? rawValue;

            try
            {
                rawValue = property.GetValue(step);
            }
            catch
            {
                continue;
            }

            var displayValue =
                FormatRemediationDisplayValue(
                    rawValue,
                    depth: 0);

            if (string.IsNullOrWhiteSpace(displayValue))
                continue;

            result.Add(
                new RemediationDisplayField(
                    HumanizeRemediationPropertyName(
                        property.Name),
                    displayValue,
                    GetInvestigationFieldOrder(
                        property.Name)));
        }

        result.Sort(
            static (left, right) =>
            {
                var orderComparison =
                    left.DisplayOrder.CompareTo(
                        right.DisplayOrder);

                return orderComparison != 0
                    ? orderComparison
                    : string.Compare(
                        left.Label,
                        right.Label,
                        StringComparison.OrdinalIgnoreCase);
            });

        return result;
    }

    private static bool ShouldHideInvestigationProperty(
        string propertyName)
    {
        var normalized = NormalizeRemediationPropertyName(
            propertyName);

        return normalized is
            "stepnumber" or
            "sequence" or
            "sequencenumber" or
            "order" or
            "sortorder";
    }

    private static int GetInvestigationFieldOrder(
        string propertyName)
    {
        var normalized = NormalizeRemediationPropertyName(
            propertyName);

        return normalized switch
        {
            "title" => 10,
            "name" => 10,
            "heading" => 10,

            "instruction" => 20,
            "instructions" => 20,
            "action" => 20,
            "actionrequired" => 20,

            "description" => 30,
            "details" => 30,
            "reason" => 30,
            "rationale" => 30,

            "evidence" => 40,
            "evidencekey" => 40,
            "evidencerequired" => 40,
            "source" => 40,

            "expectedoutcome" => 50,
            "expectedresult" => 50,
            "successcriteria" => 50,
            "verification" => 50,

            "owner" => 60,
            "responsibleparty" => 60,
            "role" => 60,

            "priority" => 70,
            "severity" => 70,
            "risklevel" => 70,

            _ => 100
        };
    }

    private static string? FormatRemediationDisplayValue(
        object? value,
        int depth)
    {
        if (value is null)
            return null;

        if (depth > 2)
            return null;

        switch (value)
        {
            case string text:
                {
                    var normalized = text.Trim();

                    return string.IsNullOrWhiteSpace(normalized)
                        ? null
                        : normalized;
                }

            case char character:
                return character.ToString();

            case bool boolean:
                return boolean ? "Yes" : "No";

            case Guid guid:
                return guid == Guid.Empty
                    ? null
                    : guid.ToString("D");

            case DateTime dateTime:
                return EnsureRemediationLocalTime(dateTime)
                    .ToString("dd MMM yyyy HH:mm:ss");

            case DateTimeOffset dateTimeOffset:
                return dateTimeOffset
                    .ToLocalTime()
                    .ToString("dd MMM yyyy HH:mm:ss");

            case DateOnly dateOnly:
                return dateOnly.ToString("dd MMM yyyy");

            case TimeOnly timeOnly:
                return timeOnly.ToString("HH:mm:ss");

            case Enum enumeration:
                return HumanizeRemediationPropertyName(
                    enumeration.ToString());

            case byte or
                 sbyte or
                 short or
                 ushort or
                 int or
                 uint or
                 long or
                 ulong or
                 float or
                 double or
                 decimal:
                return Convert.ToString(
                    value,
                    System.Globalization.CultureInfo
                        .InvariantCulture);

            case System.Text.Json.JsonElement jsonElement:
                return FormatRemediationJsonElement(
                    jsonElement,
                    depth + 1);
        }

        if (value is System.Collections.IEnumerable enumerable)
        {
            var items = new List<string>();

            foreach (var item in enumerable)
            {
                var formattedItem =
                    FormatRemediationDisplayValue(
                        item,
                        depth + 1);

                if (!string.IsNullOrWhiteSpace(
                        formattedItem))
                {
                    items.Add(formattedItem);
                }

                if (items.Count >= 10)
                    break;
            }

            return items.Count == 0
                ? null
                : string.Join(" • ", items);
        }

        var nestedValues = new List<string>();

        var nestedProperties = value
            .GetType()
            .GetProperties(
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public);

        foreach (var property in nestedProperties)
        {
            if (!property.CanRead ||
                property.GetIndexParameters().Length != 0)
            {
                continue;
            }

            object? nestedRawValue;

            try
            {
                nestedRawValue = property.GetValue(value);
            }
            catch
            {
                continue;
            }

            var nestedDisplayValue =
                FormatRemediationDisplayValue(
                    nestedRawValue,
                    depth + 1);

            if (string.IsNullOrWhiteSpace(
                    nestedDisplayValue))
            {
                continue;
            }

            nestedValues.Add(
                $"{HumanizeRemediationPropertyName(property.Name)}: " +
                nestedDisplayValue);

            if (nestedValues.Count >= 8)
                break;
        }

        return nestedValues.Count == 0
            ? null
            : string.Join("; ", nestedValues);
    }

    private static string? FormatRemediationJsonElement(
        System.Text.Json.JsonElement element,
        int depth)
    {
        return element.ValueKind switch
        {
            System.Text.Json.JsonValueKind.String =>
                element.GetString(),

            System.Text.Json.JsonValueKind.Number =>
                element.GetRawText(),

            System.Text.Json.JsonValueKind.True =>
                "Yes",

            System.Text.Json.JsonValueKind.False =>
                "No",

            System.Text.Json.JsonValueKind.Null or
            System.Text.Json.JsonValueKind.Undefined =>
                null,

            System.Text.Json.JsonValueKind.Array =>
                FormatRemediationJsonArray(
                    element,
                    depth),

            System.Text.Json.JsonValueKind.Object =>
                FormatRemediationJsonObject(
                    element,
                    depth),

            _ => element.GetRawText()
        };
    }

    private static string? FormatRemediationJsonArray(
        System.Text.Json.JsonElement element,
        int depth)
    {
        var values = new List<string>();

        foreach (var item in element.EnumerateArray())
        {
            var value =
                FormatRemediationJsonElement(
                    item,
                    depth + 1);

            if (!string.IsNullOrWhiteSpace(value))
                values.Add(value);

            if (values.Count >= 10)
                break;
        }

        return values.Count == 0
            ? null
            : string.Join(" • ", values);
    }

    private static string? FormatRemediationJsonObject(
        System.Text.Json.JsonElement element,
        int depth)
    {
        if (depth > 2)
            return null;

        var values = new List<string>();

        foreach (var property in
            element.EnumerateObject())
        {
            var value =
                FormatRemediationJsonElement(
                    property.Value,
                    depth + 1);

            if (string.IsNullOrWhiteSpace(value))
                continue;

            values.Add(
                $"{HumanizeRemediationPropertyName(property.Name)}: " +
                value);

            if (values.Count >= 8)
                break;
        }

        return values.Count == 0
            ? null
            : string.Join("; ", values);
    }

    private static string HumanizeRemediationPropertyName(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "Detail";

        var normalized = value
            .Replace('_', ' ')
            .Replace('-', ' ')
            .Trim();

        normalized =
            System.Text.RegularExpressions.Regex.Replace(
                normalized,
                @"([a-z0-9])([A-Z])",
                "$1 $2");

        normalized =
            System.Text.RegularExpressions.Regex.Replace(
                normalized,
                @"\s+",
                " ");

        if (normalized.Length == 0)
            return "Detail";

        return char.ToUpperInvariant(normalized[0]) +
               normalized[1..];
    }

    private static string NormalizeRemediationPropertyName(
        string value)
    {
        return new string(
            value
                .Where(char.IsLetterOrDigit)
                .Select(char.ToLowerInvariant)
                .ToArray());
    }

    private static DateTime EnsureRemediationLocalTime(
        DateTime value)
    {
        return value.Kind switch
        {
            DateTimeKind.Utc =>
                value.ToLocalTime(),

            DateTimeKind.Local =>
                value,

            _ => DateTime.SpecifyKind(
                    value,
                    DateTimeKind.Utc)
                .ToLocalTime()
        };
    }
    protected void OpenCopilot()
    {
        if (Details is null ||
            EventId == Guid.Empty ||
            _disposed)
        {
            return;
        }

        EnsureCopilotConversationForCurrentEvent();

        CopilotError = null;
        CopilotOpen = true;
    }

    protected void CloseCopilot()
    {
        CopilotOpen = false;
    }

    protected void ClearCopilotConversation()
    {
        CopilotMessages.Clear();
        CopilotQuestion = string.Empty;
        CopilotError = null;

        AddCopilotWelcomeMessage();
    }

    protected async Task AskCopilotSuggestionAsync(
        string question)
    {
        if (string.IsNullOrWhiteSpace(question) ||
            CopilotBusy)
        {
            return;
        }

        CopilotQuestion = question.Trim();

        await SendCopilotQuestionAsync();
    }

    protected async Task SendCopilotQuestionAsync()
    {
        if (!CanSendCopilotQuestion ||
            _disposed ||
            Details is null ||
            Event is null)
        {
            return;
        }

        EnsureCopilotConversationForCurrentEvent();

        var question = CopilotQuestion.Trim();

        if (question.Length > MaximumCopilotQuestionLength)
        {
            CopilotError =
                $"The question cannot exceed " +
                $"{MaximumCopilotQuestionLength:N0} characters.";

            return;
        }

        var conversationHistory = CopilotMessages
            .Where(message =>
                !message.IsError &&
                (
                    string.Equals(
                        message.Role,
                        "user",
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        message.Role,
                        "assistant",
                        StringComparison.OrdinalIgnoreCase)
                ))
            .TakeLast(12)
            .ToArray();

        CopilotMessages.Add(
            new ExecutionEventCopilotTurn
            {
                Role = "user",
                Content = question,
                CreatedAtUtc = DateTime.UtcNow
            });

        CopilotQuestion = string.Empty;
        CopilotError = null;
        CopilotBusy = true;

        await InvokeAsync(StateHasChanged);

        try
        {
            var response =
                await EventCopilotService.AskAsync(
                    new ExecutionEventCopilotRequest
                    {
                        EventId = EventId,
                        Question = question,
                        Context = BuildCopilotContext(),
                        History = conversationHistory
                    },
                    _lifetime.Token);

            if (response.Succeeded)
            {
                CopilotMessages.Add(
                    new ExecutionEventCopilotTurn
                    {
                        Role = "assistant",
                        Content = response.Answer,
                        CreatedAtUtc = DateTime.UtcNow,
                        EvidenceReferences =
                            response.EvidenceReferences,
                        SuggestedQuestions =
                            response.SuggestedQuestions
                    });
            }
            else
            {
                var errorMessage =
                    string.IsNullOrWhiteSpace(response.Answer)
                        ? "The AI Copilot could not answer the question."
                        : response.Answer;

                CopilotError = errorMessage;

                CopilotMessages.Add(
                    new ExecutionEventCopilotTurn
                    {
                        Role = "assistant",
                        Content = errorMessage,
                        CreatedAtUtc = DateTime.UtcNow,
                        IsError = true
                    });
            }

            TrimCopilotConversation();
        }
        catch (UnauthorizedAccessException ex)
        {
            CopilotError = ex.Message;

            CopilotMessages.Add(
                new ExecutionEventCopilotTurn
                {
                    Role = "assistant",
                    Content = ex.Message,
                    CreatedAtUtc = DateTime.UtcNow,
                    IsError = true
                });

            Logger.LogWarning(
                ex,
                "Execution event Copilot access was denied. " +
                "EventId: {EventId}",
                EventId);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the request.
        }
        catch (Exception ex)
        {
            const string message =
                "The AI Copilot could not process the question. " +
                "The event workspace remains available.";

            CopilotError = message;

            CopilotMessages.Add(
                new ExecutionEventCopilotTurn
                {
                    Role = "assistant",
                    Content = message,
                    CreatedAtUtc = DateTime.UtcNow,
                    IsError = true
                });

            Logger.LogError(
                ex,
                "Execution event Copilot request failed. " +
                "EventId: {EventId}",
                EventId);
        }
        finally
        {
            CopilotBusy = false;

            if (!_disposed)
            {
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    private ExecutionEventCopilotContext BuildCopilotContext()
    {
        if (Details is null ||
            Event is null)
        {
            throw new InvalidOperationException(
                "The execution event context is not available.");
        }

        var evidence =
            RemediationAssessment?.Evidence
                .Where(item =>
                    !string.IsNullOrWhiteSpace(item.Label) ||
                    !string.IsNullOrWhiteSpace(item.Value))
                .Select(item =>
                    new ExecutionEventCopilotEvidence
                    {
                        Label = item.Label?.Trim() ??
                                "Execution evidence",

                        Value = item.Value?.Trim() ??
                                "Not available"
                    })
                .Take(20)
                .ToArray()
            ??
            Array.Empty<ExecutionEventCopilotEvidence>();

        var handlerEvidence = Details.Handlers
            .Select(handler =>
                $"Handler={handler.HandlerName}; " +
                $"Status={handler.Status}; " +
                $"Attempts={handler.AttemptCount}; " +
                $"ErrorCode={handler.LastErrorCode ?? "None"}")
            .Take(15)
            .ToArray();

        var operationHistory = Details.Operations
            .OrderByDescending(operation =>
                operation.CreatedAtUtc)
            .Select(operation =>
                $"Operation={operation.OperationType}; " +
                $"Status={operation.Status}; " +
                $"Actor={operation.ActorUserId ?? "Unknown"}; " +
                $"Occurred={operation.CreatedAtUtc:O}")
            .Take(15)
            .ToArray();

        var recommendations = SafeRecommendations
            .Select(recommendation =>
                $"{recommendation.Title}: " +
                $"{recommendation.Description}; " +
                $"Action={recommendation.ActionCode}; " +
                $"Risk={recommendation.RiskLevel}; " +
                $"PolicyAllows={recommendation.PolicyAllowsAction}; " +
                $"AiRecommended={recommendation.AiRecommendsAction}")
            .Take(10)
            .ToArray();

        var investigationSteps =
            RemediationAssessment?.InvestigationSteps
                .Select(
                    (step, index) =>
                    {
                        var fields =
                            GetInvestigationStepFields(step);

                        if (fields.Count == 0)
                        {
                            return
                                $"Step {index + 1}: " +
                                "No displayable information.";
                        }

                        return
                            $"Step {index + 1}: " +
                            string.Join(
                                " • ",
                                fields.Select(field =>
                                    $"{field.Label}: {field.Value}"));
                    })
                .Take(10)
                .ToArray()
            ??
            Array.Empty<string>();

        var uncertainties =
            RemediationAssessment?.Uncertainties
                .Where(value =>
                    !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Take(10)
                .ToArray()
            ??
            Array.Empty<string>();

        return new ExecutionEventCopilotContext
        {
            EventType = Details.EventType,
            Status = Details.Status,
            AggregateType = Details.AggregateType,
            AggregateId = Details.AggregateId,
            CorrelationId = Details.CorrelationId,
            OccurredAtUtc = Details.OccurredAtUtc,
            AttemptCount = Details.AttemptCount,
            LockedUntilUtc = Details.LockedUntilUtc,
            CurrentHandler = CurrentHandlerText,
            LastErrorCode = Details.LastErrorCode,
            LastError = Details.LastError,

            AssessmentSource =
                RemediationAssessment?.AssessmentSource,

            PrimaryDiagnosis =
                RemediationAssessment?.PrimaryDiagnosis,

            AssessmentSummary =
                RemediationAssessment?.Summary,

            Disposition =
                RemediationAssessment?.Disposition,

            ConfidenceLevel =
                RemediationAssessment?.ConfidenceLevel,

            ConfidenceScore =
                RemediationAssessment?.ConfidenceScore,

            IsReadOnly = IsTerminalReadOnly,

            CanRequeue = CanRequeue,
            CanReplayHandler = CanReplayHandler,
            CanReleaseLease = CanReleaseLease,
            CanIgnore = CanIgnore,

            Evidence = evidence,
            HandlerEvidence = handlerEvidence,
            OperationHistory = operationHistory,
            Recommendations = recommendations,
            InvestigationSteps = investigationSteps,
            Uncertainties = uncertainties
        };
    }

    private void EnsureCopilotConversationForCurrentEvent()
    {
        if (_copilotConversationEventId == EventId &&
            CopilotMessages.Count > 0)
        {
            return;
        }

        CopilotMessages.Clear();
        CopilotQuestion = string.Empty;
        CopilotError = null;
        _copilotConversationEventId = EventId;

        AddCopilotWelcomeMessage();
    }

    private void AddCopilotWelcomeMessage()
    {
        CopilotMessages.Add(
            new ExecutionEventCopilotTurn
            {
                Role = "assistant",
                Content =
                    $"I am ready to help you analyze " +
                    $"'{EventName}'. I will use the event evidence, " +
                    $"handler history, remediation assessment and " +
                    $"current operation policy. I cannot perform " +
                    $"an operation on your behalf.",
                CreatedAtUtc = DateTime.UtcNow
            });
    }

    private void TrimCopilotConversation()
    {
        while (CopilotMessages.Count >
               MaximumCopilotConversationTurns)
        {
            var removalIndex =
                CopilotMessages.Count > 1
                    ? 1
                    : 0;

            CopilotMessages.RemoveAt(removalIndex);
        }
    }

    private void ResetCopilotState()
    {
        CopilotOpen = false;
        CopilotBusy = false;
        CopilotQuestion = string.Empty;
        CopilotError = null;
        CopilotMessages.Clear();
        _copilotConversationEventId = Guid.Empty;
    }
    protected async Task ReloadAsync()
    {
        if (_disposed ||
            _loading ||
            EventId == Guid.Empty)
        {
            return;
        }

        _loading = true;
        Error = null;
        Feedback = null;
        LoadState = WorkspaceLoadState.Loading;

        try
        {
            var cancellationToken = _lifetime.Token;

            Access = await AccessService.GetAsync(
                cancellationToken);

            if (!Access.CanReadWorkspace)
            {
                ResetWorkspace();
                LoadState = WorkspaceLoadState.Unauthorized;
                return;
            }

            /*
             * GetEventAsync is the authoritative event lookup.
             * Do not make the detail page depend on SearchEventsAsync.
             */
            var details = await Gateway.GetEventAsync(
                EventId,
                cancellationToken);

            if (details is null)
            {
                ResetWorkspace();

                Error = new WorkspaceError(
                    "Execution event not found",
                    "The requested execution event does not exist or is " +
                    "not visible to the current operational workspace.",
                    "EventNotFound");

                LoadState = WorkspaceLoadState.Error;
                return;
            }

            Details = details;

            /*
             * Construct the row model from the authoritative details.
             * This removes the unnecessary second list query and prevents
             * false EventNotFound results.
             */
            Event = MapEventFromDetails(details);

            SelectDefaultHandler();

            /*
             * The core workspace is now valid and can be displayed.
             * AI assessment loading must not determine whether the event
             * itself exists.
             */
            LoadState = WorkspaceLoadState.Ready;

            await InvokeAsync(StateHasChanged);

            await LoadRemediationAssessmentSafelyAsync(
                forceRefresh: false,
                cancellationToken);
        }
        catch (UnauthorizedAccessException ex)
        {
            ResetWorkspace();

            Error = new WorkspaceError(
                "Execution event access denied",
                ex.Message,
                "AccessDenied");

            LoadState = WorkspaceLoadState.Unauthorized;

            Logger.LogWarning(
                ex,
                "Execution event access was denied. EventId: {EventId}",
                EventId);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the pending load.
        }
        catch (Exception ex)
        {
            ResetWorkspace();

            Error = new WorkspaceError(
                "Execution event failed",
                "The event workspace could not be loaded. Review the " +
                "server logs for the complete failure details.",
                "UnexpectedFailure");

            LoadState = WorkspaceLoadState.Error;

            Logger.LogError(
                ex,
                "Failed to load execution event details. " +
                "EventId: {EventId}",
                EventId);
        }
        finally
        {
            _loading = false;

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }
    }
    protected void NavigateBack()
    {
        Navigation.NavigateTo(GetSafeReturnUrl());
    }

    protected async Task CopyEventIdAsync()
    {
        await CopyIdentifierAsync(
            EventId.ToString("D"),
            "EventId");
    }

    protected async Task CopyCorrelationIdAsync()
    {
        if (Details is null)
        {
            return;
        }

        await CopyIdentifierAsync(
            Details.CorrelationId.ToString("D"),
            "CorrelationId");
    }

    protected void OnHandlerSelected(
        RowSelectEventArgs<OperationHandlerRow> args)
    {
        if (args.Data is null)
        {
            return;
        }

        SelectedHandler = args.Data;
        Feedback = null;
    }

    protected Task RequeueDeadLetterAsync() =>
        RunOperationAsync(
            operationName: "RequeueDeadLetter",
            operation: (
                eventId,
                commandId,
                cancellationToken) =>
                Gateway.RequeueDeadLetterAsync(
                    eventId,
                    OperationComment.Trim(),
                    commandId,
                    cancellationToken),
            canExecute: () => CanRequeue);

    protected Task ReplaySelectedHandlerAsync() =>
        RunOperationAsync(
            operationName: "ReplayHandler",
            operation: (
                eventId,
                commandId,
                cancellationToken) =>
                Gateway.ReplayHandlerAsync(
                    eventId,
                    SelectedHandler?.HandlerName ?? string.Empty,
                    OperationComment.Trim(),
                    commandId,
                    cancellationToken),
            canExecute: () => CanReplayHandler);

    protected Task ReleaseExpiredLeaseAsync() =>
        RunOperationAsync(
            operationName: "ReleaseExpiredLease",
            operation: (
                eventId,
                commandId,
                cancellationToken) =>
                Gateway.ReleaseExpiredLeaseAsync(
                    eventId,
                    OperationComment.Trim(),
                    commandId,
                    cancellationToken),
            canExecute: () => CanReleaseLease);

    protected Task IgnoreSelectedEventAsync() =>
        RunOperationAsync(
            operationName: "IgnoreEvent",
            operation: (
                eventId,
                commandId,
                cancellationToken) =>
                Gateway.IgnoreEventAsync(
                    eventId,
                    OperationComment.Trim(),
                    commandId,
                    cancellationToken),
            canExecute: () => CanIgnore);

    protected string StatusCss(string? status) =>
        NormalizeStatus(status) switch
        {
            "published" => "status-published",
            "processed" => "status-published",
            "completed" => "status-published",

            "pending" => "status-pending",
            "processing" => "status-processing",
            "retry" => "status-retry",

            "deadletter" => "status-dead-letter",
            "failed" => "status-dead-letter",

            "ignored" => "status-ignored",

            _ => "status-neutral"
        };

    protected string StatusLabel(string? status)
    {
        if (StatusEquals(status, "DeadLetter"))
        {
            return "Dead letter";
        }

        return string.IsNullOrWhiteSpace(status)
            ? "Unknown"
            : status.Trim();
    }

    protected string LeaseText(
        DateTime? lockedUntilUtc)
    {
        if (!lockedUntilUtc.HasValue)
        {
            return "—";
        }

        var remaining =
            lockedUntilUtc.Value - DateTime.UtcNow;

        if (remaining <= TimeSpan.Zero)
        {
            return "Expired";
        }

        if (remaining.TotalDays >= 1)
        {
            return
                $"{(int)remaining.TotalDays}d " +
                $"{remaining.Hours}h";
        }

        if (remaining.TotalHours >= 1)
        {
            return
                $"{(int)remaining.TotalHours}h " +
                $"{remaining.Minutes}m";
        }

        return
            $"{Math.Max(0, remaining.Minutes)}m " +
            $"{Math.Max(0, remaining.Seconds)}s";
    }

    protected string LeaseCss(
        DateTime? lockedUntilUtc)
    {
        if (!lockedUntilUtc.HasValue)
        {
            return "lease-neutral";
        }

        var remaining =
            lockedUntilUtc.Value - DateTime.UtcNow;

        if (remaining <= TimeSpan.Zero)
        {
            return "lease-expired";
        }

        return remaining <= TimeSpan.FromMinutes(5)
            ? "lease-warning"
            : "lease-healthy";
    }

    protected string EventDotCss() =>
        StatusCss(Event?.Status) switch
        {
            "status-published" => "event-dot-success",
            "status-retry" => "event-dot-warning",
            "status-dead-letter" => "event-dot-danger",
            "status-processing" => "event-dot-violet",
            "status-pending" => "event-dot-blue",
            _ => "event-dot-neutral"
        };

    private async Task RunOperationAsync(
        string operationName,
        Func<
            Guid,
            Guid,
            CancellationToken,
            Task<CommandFeedback>> operation,
        Func<bool> canExecute)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(operationName);
        ArgumentNullException.ThrowIfNull(operation);
        ArgumentNullException.ThrowIfNull(canExecute);

        if (_disposed ||
            Event is null ||
            !canExecute())
        {
            return;
        }

        Busy = true;
        Error = null;
        Feedback = null;

        var commandId = Guid.NewGuid();

        await InvokeAsync(StateHasChanged);

        try
        {
            Feedback = await operation(
                EventId,
                commandId,
                _lifetime.Token);

            if (Feedback.Succeeded)
            {
                OperationComment = string.Empty;
                OperationConfirmed = false;
                SelectedHandler = null;

                await ReloadAfterOperationAsync();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Feedback = CommandFeedback.Failure(
                "AccessDenied",
                ex.Message);

            Logger.LogWarning(
                ex,
                "Execution operation was denied. " +
                "Operation: {Operation}, " +
                "EventId: {EventId}, " +
                "CommandId: {CommandId}",
                operationName,
                EventId,
                commandId);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the operation.
        }
        catch (Exception ex)
        {
            Feedback = CommandFeedback.Failure(
                "UnexpectedFailure",
                "The execution operation failed unexpectedly. " +
                "Review the server logs before retrying.");

            Logger.LogError(
                ex,
                "Execution operation failed. " +
                "Operation: {Operation}, " +
                "EventId: {EventId}, " +
                "CommandId: {CommandId}",
                operationName,
                EventId,
                commandId);
        }
        finally
        {
            Busy = false;

            if (!_disposed)
            {
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    private async Task ReloadAfterOperationAsync()
    {
        var cancellationToken = _lifetime.Token;

        var detailsTask = Gateway.GetEventAsync(
            EventId,
            cancellationToken);

        var eventsTask = Gateway.SearchEventsAsync(
            new OperationEventSearch
            {
                PageNumber = 1,
                PageSize = 200
            },
            cancellationToken);
        var assessmentTask =
            Gateway.GetRemediationAssessmentAsync(
                EventId,
                forceRefresh: true,
                cancellationToken);

        await Task.WhenAll(
            detailsTask,
            eventsTask,
            assessmentTask);

        Details = await detailsTask;

        RemediationAssessment = await assessmentTask;

        Details = await detailsTask;

        Event = (await eventsTask)
            .Items
            .FirstOrDefault(row =>
                row.EventId == EventId);

        SelectDefaultHandler();
    }

    private void SelectDefaultHandler()
    {
        if (Details is null)
        {
            SelectedHandler = null;
            return;
        }

        SelectedHandler =
            Details.Handlers.FirstOrDefault(
                IsReplayEligibleHandler)
            ??
            Details.Handlers.FirstOrDefault(handler =>
                StatusEquals(handler.Status, "Processing"))
            ??
            Details.Handlers.FirstOrDefault();
    }

    private IReadOnlyList<SafeActionRecommendation>
        BuildSafeRecommendations()
    {
        var status = NormalizeStatus(EventStatus);

        return status switch
        {
            "deadletter" =>
            [
                new SafeActionRecommendation(
                    "Review the terminal failure",
                    HasActualError
                        ? "Read the captured error and confirm that its " +
                          "underlying cause has been resolved."
                        : "Review the handler evidence and confirm why " +
                          "automatic processing ended.",
                    "e-warning"),

                new SafeActionRecommendation(
                    "Choose the least disruptive recovery",
                    HasReplayCandidate
                        ? "Replay the affected handler when the failure is " +
                          "isolated; requeue only when the full event must " +
                          "run again."
                        : "Requeue only after confirming that another full " +
                          "delivery attempt is safe.",
                    "e-repeat"),

                new SafeActionRecommendation(
                    "Ignore only with business evidence",
                    "Ignore the event only when it is obsolete, duplicated, " +
                    "or would create an incorrect business outcome.",
                    "e-close")
            ],

            "retry" =>
            [
                new SafeActionRecommendation(
                    "Review handler evidence",
                    HasReplayCandidate
                        ? "A failed or retrying handler is available for " +
                          "controlled replay."
                        : "No handler is presently eligible for manual " +
                          "replay.",
                    "e-search"),

                new SafeActionRecommendation(
                    "Avoid duplicating completed delivery",
                    "Replay only an eligible handler instead of restarting " +
                    "handlers that already completed.",
                    "e-repeat"),

                new SafeActionRecommendation(
                    "Verify the resulting audit",
                    "After replay, confirm the updated handler status and " +
                    "operation audit result.",
                    "e-clock")
            ],

            "processing" when StateAllowsReleaseLease =>
            [
                new SafeActionRecommendation(
                    "Confirm the lease is stale",
                    "Verify that the lease has expired and that no active " +
                    "worker is still processing the event.",
                    "e-clock"),

                new SafeActionRecommendation(
                    "Release only the expired lease",
                    "Lease release returns the event to controlled retry " +
                    "without altering completed evidence.",
                    "e-unlock"),

                new SafeActionRecommendation(
                    "Monitor the next dispatch",
                    "Confirm that the event returns to a valid delivery " +
                    "state after release.",
                    "e-refresh")
            ],

            "processing" =>
            [
                new SafeActionRecommendation(
                    "Do not interrupt the active worker",
                    "The processing lease remains active and manual release " +
                    "is disabled.",
                    "e-clock"),

                new SafeActionRecommendation(
                    "Review current handler state",
                    "Use delivery evidence to confirm which handler owns the " +
                    "active processing attempt.",
                    "e-search"),

                new SafeActionRecommendation(
                    "Wait for a terminal or expired state",
                    "The workspace will expose a controlled action only when " +
                    "the event becomes eligible.",
                    "e-info")
            ],

            "pending" =>
            [
                new SafeActionRecommendation(
                    "Allow dispatcher processing",
                    "Pending events are controlled by the normal outbox " +
                    "dispatcher.",
                    "e-clock"),

                new SafeActionRecommendation(
                    "Review age before escalation",
                    "Investigate dispatcher health when the event remains " +
                    "pending beyond the expected processing window.",
                    "e-search"),

                new SafeActionRecommendation(
                    "Do not force a manual operation",
                    "No remediation action is available while this event is " +
                    "in a normal pending state.",
                    "e-info")
            ],

            "published" or "processed" or "completed" =>
            [
                new SafeActionRecommendation(
                    "No remediation required",
                    "The event completed processing and is retained for " +
                    "operational audit.",
                    "e-check"),

                new SafeActionRecommendation(
                    "Review retained evidence",
                    "Handler deliveries show which subscribers completed the " +
                    "event.",
                    "e-search"),

                new SafeActionRecommendation(
                    "Use history for investigation",
                    "Any previous controlled actions remain visible in the " +
                    "operation audit.",
                    "e-clock")
            ],

            "ignored" =>
            [
                new SafeActionRecommendation(
                    "Review the ignore decision",
                    "The event is retained as an audit record of the " +
                    "authorized ignore operation.",
                    "e-search"),

                new SafeActionRecommendation(
                    "No further operation permitted",
                    "Ignored events cannot be requeued or replayed from this " +
                    "workspace.",
                    "e-info"),

                new SafeActionRecommendation(
                    "Use operation history for evidence",
                    "Review the actor, timestamp, status, and recorded " +
                    "justification.",
                    "e-clock")
            ],

            _ =>
            [
                new SafeActionRecommendation(
                    "Review event evidence",
                    "Inspect the event state, handler records, actual error, " +
                    "and operation history.",
                    "e-search"),

                new SafeActionRecommendation(
                    "Do not force an unsupported action",
                    "No controlled operation is currently valid for this " +
                    "event state.",
                    "e-info"),

                new SafeActionRecommendation(
                    "Escalate through governance",
                    "Use the recorded event identifiers when raising an " +
                    "operational investigation.",
                    "e-comment-show")
            ]
        };
    }

    private IReadOnlyList<EventTimelineItem>
        BuildTimeline()
    {
        var items = new List<EventTimelineItem>();

        if (Event is not null)
        {
            items.Add(
                new EventTimelineItem(
                    "Event captured",
                    Event.OccurredAtUtc
                        .ToLocalTime()
                        .ToString("dd MMM yyyy HH:mm:ss"),
                    "The execution event entered the outbox.",
                    "completed"));

            items.Add(
                new EventTimelineItem(
                    $"{Event.AttemptCount} delivery attempt(s) recorded",
                    "Current outbox evidence",
                    $"Current event status: " +
                    $"{StatusLabel(Event.Status)}.",
                    StatusEquals(Event.Status, "Published") ||
                    StatusEquals(Event.Status, "Processed") ||
                    StatusEquals(Event.Status, "Completed")
                        ? "completed"
                        : Event.AttemptCount > 0
                            ? "attention"
                            : "current"));
        }

        if (Details is not null)
        {
            foreach (var operation in Details.Operations
                         .OrderBy(item => item.CreatedAtUtc)
                         .TakeLast(8))
            {
                var operationDescription =
                    string.IsNullOrWhiteSpace(operation.ActorUserId)
                        ? $"Operation status: {operation.Status}."
                        : $"{operation.Status} by " +
                          $"{operation.ActorUserId}.";

                items.Add(
                    new EventTimelineItem(
                        string.IsNullOrWhiteSpace(
                            operation.OperationType)
                            ? "Controlled operation"
                            : operation.OperationType,
                        operation.CreatedAtUtc
                            .ToLocalTime()
                            .ToString("dd MMM yyyy HH:mm:ss"),
                        operationDescription,
                        IsSuccessfulStatus(operation.Status)
                            ? "completed"
                            : "attention"));
            }
        }

        if (items.Count == 0)
        {
            items.Add(
                new EventTimelineItem(
                    "Timeline unavailable",
                    "—",
                    "No event or operation timestamps are available.",
                    "current"));
        }

        return items;
    }

    private async Task CopyIdentifierAsync(
        string value,
        string identifierName)
    {
        if (string.IsNullOrWhiteSpace(value) ||
            _disposed)
        {
            return;
        }

        try
        {
            await JavaScript.InvokeVoidAsync(
                "navigator.clipboard.writeText",
                _lifetime.Token,
                value);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled clipboard access.
        }
        catch (JSException ex)
        {
            Logger.LogWarning(
                ex,
                "Could not copy execution identifier. " +
                "Identifier: {IdentifierName}",
                identifierName);
        }
        catch (JSDisconnectedException ex)
        {
            Logger.LogDebug(
                ex,
                "Clipboard access was skipped because the Blazor circuit " +
                "was disconnected. Identifier: {IdentifierName}",
                identifierName);
        }
    }

    private string GetSafeReturnUrl()
    {
        if (!string.IsNullOrWhiteSpace(ReturnUrl) &&
            ReturnUrl.StartsWith(
                "/execution/operations",
                StringComparison.OrdinalIgnoreCase) &&
            !ReturnUrl.StartsWith(
                "//",
                StringComparison.Ordinal))
        {
            return ReturnUrl;
        }

        return "/execution/operations";
    }

    private static bool IsReplayEligibleHandler(
        OperationHandlerRow handler)
    {
        ArgumentNullException.ThrowIfNull(handler);

        return StatusEquals(handler.Status, "Retry") ||
               StatusEquals(handler.Status, "Failed") ||
               StatusEquals(handler.Status, "DeadLetter");
    }

    private static bool IsSuccessfulStatus(
        string? status) =>
        StatusEquals(status, "Succeeded") ||
        StatusEquals(status, "Completed") ||
        StatusEquals(status, "Published") ||
        StatusEquals(status, "Processed");

    private static string BuildActionCardCss(
        bool enabled,
        string? variant = null)
    {
        var css = "execution-action-card";

        if (!string.IsNullOrWhiteSpace(variant))
        {
            css += " " + variant.Trim();
        }

        if (!enabled)
        {
            css += " action-disabled";
        }

        return css;
    }

    private static string FormatRelativeTime(
        DateTime occurredAtUtc)
    {
        var elapsed =
            DateTime.UtcNow - occurredAtUtc;

        if (elapsed < TimeSpan.Zero)
        {
            return "just now";
        }

        if (elapsed.TotalSeconds < 60)
        {
            return "just now";
        }

        if (elapsed.TotalMinutes < 60)
        {
            var minutes =
                Math.Max(1, (int)elapsed.TotalMinutes);

            return
                $"{minutes} minute" +
                $"{(minutes == 1 ? string.Empty : "s")} ago";
        }

        if (elapsed.TotalHours < 24)
        {
            var hours =
                Math.Max(1, (int)elapsed.TotalHours);

            return
                $"{hours} hour" +
                $"{(hours == 1 ? string.Empty : "s")} ago";
        }

        var days =
            Math.Max(1, (int)elapsed.TotalDays);

        return
            $"{days} day" +
            $"{(days == 1 ? string.Empty : "s")} ago";
    }

    private static string NormalizeStatus(
        string? status) =>
        (status ?? string.Empty)
            .Trim()
            .Replace(" ", string.Empty)
            .Replace("-", string.Empty)
            .ToLowerInvariant();

    private static bool StatusEquals(
        string? value,
        string expected) =>
        string.Equals(
            NormalizeStatus(value),
            NormalizeStatus(expected),
            StringComparison.Ordinal);

    private void ResetWorkspace()
    {
        Event = null;
        Details = null;
        SelectedHandler = null;
        RemediationAssessment = null;
        RemediationRefreshing = false;
        OperationComment = string.Empty;
        OperationConfirmed = false;

        ResetCopilotState();
    }

    public ValueTask DisposeAsync()
    {
        if (_disposed)
        {
            return ValueTask.CompletedTask;
        }

        _disposed = true;

        _lifetime.Cancel();
        _lifetime.Dispose();

        return ValueTask.CompletedTask;
    }

    protected sealed record SafeActionRecommendation(
        string Title,
        string Description,
        string IconCss);

    protected sealed record EventTimelineItem(
        string Title,
        string Timestamp,
        string Description,
        string CssClass);
}