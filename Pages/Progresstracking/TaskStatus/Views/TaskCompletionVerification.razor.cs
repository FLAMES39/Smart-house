// Advanced completion verification workspace presentation state.
using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using Syncfusion.Blazor.DropDowns;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Views;

public partial class TaskCompletionVerification : IAsyncDisposable
{
    private readonly CancellationTokenSource _disposeCts = new();

    [Inject]
    private ITaskCompletionVerificationQueryService QueryService { get; set; } = default!;

    [Inject]
    private ITaskCompletionVerificationCommandService CommandService { get; set; } = default!;

    private SfToast? _toast;
    private bool _isLoading;
    private bool _isDetailsLoading;
    private bool _isProcessing;
    private bool _hasLoaded;
    private bool _isAllProjects;
    private bool _showRefinePanel;
    private string? _activeProjectCode;
    private string _searchText = string.Empty;
    private string _projectFilter = FilterAll;
    private string _priorityFilter = FilterAll;
    private string _ageFilter = FilterAll;
    private string _decisionComment = string.Empty;
    private string _returnReasonCode =
        CompletionVerificationReasonCodes.AcceptanceCriteriaNotMet;
    private VerificationWorkspaceTab _activeTab = VerificationWorkspaceTab.Checklist;
    private VerificationQueueView _queueView = VerificationQueueView.AssignedToMe;
    private VerificationDecisionOutcome _selectedDecision =
        VerificationDecisionOutcome.Approve;

    private List<TaskCompletionVerificationQueueItem> _items = [];
    private List<TaskCompletionVerificationQueueItem> _roleHistoryItems = [];
    private List<TaskCompletionVerificationQueueItem> _visibleItems = [];
    private TaskCompletionVerificationQueueItem? _selectedItem;
    private TaskCompletionVerificationDetails? _selectedDetails;
    private TaskCompletionVerificationGovernance? _selectedGovernance;

    private const string FilterAll = "All";

    private static IReadOnlyList<VerificationReasonOption> ReasonOptions { get; } =
    [
        new(
            CompletionVerificationReasonCodes.AcceptanceCriteriaNotMet,
            "Acceptance criteria not met"),
        new(
            CompletionVerificationReasonCodes.QualityIssue,
            "Quality issue"),
        new(
            CompletionVerificationReasonCodes.MissingEvidence,
            "Missing evidence"),
        new(
            CompletionVerificationReasonCodes.ScopeIncomplete,
            "Scope incomplete"),
        new(
            CompletionVerificationReasonCodes.DefectFound,
            "Defect found"),
        new(
            CompletionVerificationReasonCodes.Other,
            "Other")
    ];

    private static IReadOnlyList<VerificationFilterOption> PriorityOptions { get; } =
    [
        new("All priorities", FilterAll),
        new("Critical", "Critical"),
        new("High", "High"),
        new("Medium", "Medium"),
        new("Normal", "Normal"),
        new("Low", "Low")
    ];

    private static IReadOnlyList<VerificationFilterOption> AgeOptions { get; } =
    [
        new("All review ages", FilterAll),
        new("0–2 days", "0-2"),
        new("3–4 days", "3-4"),
        new("5+ days", "5+")
    ];

    private IReadOnlyList<VerificationFilterOption> ProjectOptions
    {
        get
        {
            var options = new List<VerificationFilterOption>
            {
                new("All projects", FilterAll)
            };

            options.AddRange(
                QueueSourceItems
                    .Select(item => item.ProjectCode?.Trim() ?? string.Empty)
                    .Where(value => !string.IsNullOrWhiteSpace(value))
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                    .Select(value => new VerificationFilterOption(
                        $"Project {value}",
                        value)));

            return options;
        }
    }

    private static IReadOnlyList<VerificationTabOption> VerificationTabs { get; } =
    [
        new("✓", "Review Checklist", VerificationWorkspaceTab.Checklist),
        new("▧", "Evidence & Notes", VerificationWorkspaceTab.Evidence),
        new("◷", "Execution History", VerificationWorkspaceTab.History),
        new("☷", "Task Details", VerificationWorkspaceTab.TaskDetails),
        new("◇", "Comments", VerificationWorkspaceTab.Comments)
    ];

    private int PendingCount => _items.Count;

    private int AllCount => AllQueueItems.Count;

    private int OverdueCount =>
        _items.Count(item => item.IsPastTaskFinishDate);

    private int HighPriorityCount =>
        _items.Count(item =>
            string.Equals(item.Priority, "High", StringComparison.OrdinalIgnoreCase) ||
            string.Equals(item.Priority, "Critical", StringComparison.OrdinalIgnoreCase));

    private int ReadyForDecisionCount =>
        _items.Count(IsCoreReviewReady);

    private int AtRiskCount =>
        _items.Count(IsAtRisk);

    private IReadOnlyList<TaskCompletionVerificationQueueItem> AllQueueItems =>
        _items
            .Concat(_roleHistoryItems)
            .GroupBy(item => item.SubmissionCommandId)
            .Select(group => group.First())
            .OrderByDescending(item => item.AgeDays)
            .ThenByDescending(item => item.SubmittedAtUtc)
            .ToArray();

    private IReadOnlyList<TaskCompletionVerificationQueueItem> QueueSourceItems =>
        _queueView == VerificationQueueView.All
            ? AllQueueItems
            : _items;

    private double AverageReviewAge =>
        _items.Count == 0
            ? 0d
            : _items.Average(item => (double)item.AgeDays);

    private double SlaCompliance =>
        _items.Count == 0
            ? 100d
            : (_items.Count(item => item.AgeDays <= 2) * 100d) / _items.Count;

    private IReadOnlyList<VerificationChecklistItem> ChecklistItems =>
        BuildChecklistItems();

    private int ChecklistCompleted =>
        ChecklistItems.Count(item => item.Passed);

    private IReadOnlyList<TaskCompletionVerificationQueueItem> OverdueVisibleItems =>
        _visibleItems
            .Where(item =>
                !IsHistoricalItem(item) &&
                item.IsPastTaskFinishDate)
            .ToArray();

    private IReadOnlyList<TaskCompletionVerificationQueueItem> WithinTargetVisibleItems =>
        _visibleItems
            .Where(item =>
                !IsHistoricalItem(item) &&
                !item.IsPastTaskFinishDate)
            .ToArray();

    private IReadOnlyList<TaskCompletionVerificationQueueItem> RoleHistoryVisibleItems =>
        _visibleItems
            .Where(IsHistoricalItem)
            .ToArray();

    private bool IsApprovalSelected =>
        _selectedDecision == VerificationDecisionOutcome.Approve;

    private bool IsReturnSelected =>
        _selectedDecision == VerificationDecisionOutcome.ReturnForRework;

    private bool IsSelectedReviewReady =>
        ChecklistItems.Count > 0 &&
        ChecklistCompleted == ChecklistItems.Count;

    private bool IsHistoricalSelection =>
        _selectedItem is not null &&
        IsHistoricalItem(_selectedItem);

    private string SelectedExecutionStateText
    {
        get
        {
            var latestAudit = _selectedDetails?.AuditTrail
                .FirstOrDefault();
            var state = latestAudit is null
                ? string.Empty
                : Convert.ToString(latestAudit.NewState) ?? string.Empty;

            return string.IsNullOrWhiteSpace(state)
                ? IsHistoricalSelection
                    ? "Governed"
                    : "Verifying"
                : state.Trim();
        }
    }

    private string SelectedDecisionStatusText =>
        string.IsNullOrWhiteSpace(_selectedGovernance?.RequestStatus)
            ? IsHistoricalSelection
                ? "Action recorded"
                : "Pending"
            : _selectedGovernance.RequestStatus.Trim();

    private string SelectedExecutionPhaseText =>
        SelectedExecutionStateText switch
        {
            "Completed" or "Cancelled" => "Closure",
            "Executing" or "Paused" or "Blocked" => "Delivery",
            "Prepared" => "Readiness",
            "Draft" or "Planned" => "Planning",
            _ => "Verification"
        };

    private int HistoricalDecisionCount =>
        _selectedGovernance?.Decisions.Count ?? 0;

    private bool CanApproveDecision =>
        !_isProcessing &&
        !_isAllProjects &&
        !IsHistoricalSelection &&
        _selectedDetails is not null &&
        _selectedDetails.Submission.ExecutionVersion > 0 &&
        _decisionComment.Trim().Length >= 5;

    private bool CanReturnDecision =>
        CanApproveDecision &&
        CompletionVerificationReasonCodes.All.Contains(_returnReasonCode);

    private bool CanConfirmDecision =>
        _selectedDecision switch
        {
            VerificationDecisionOutcome.Approve => CanApproveDecision,
            VerificationDecisionOutcome.ReturnForRework => CanReturnDecision,
            _ => false
        };

    private int DecisionReadinessScore
    {
        get
        {
            if (_selectedDetails is null || ChecklistItems.Count == 0)
                return 0;

            var score = (int)Math.Round(
                ChecklistCompleted * 100d / ChecklistItems.Count,
                MidpointRounding.AwayFromZero);
            var submission = _selectedDetails.Submission;

            if (submission.IsPastTaskFinishDate)
                score -= 8;

            if (submission.AgeDays > 2)
                score -= 12;

            return Math.Clamp(score, 0, 100);
        }
    }

    private int DecisionExceptionCount
    {
        get
        {
            if (_selectedDetails is null)
                return 0;

            var submission = _selectedDetails.Submission;
            var exceptions = ChecklistItems.Count - ChecklistCompleted;

            if (submission.IsPastTaskFinishDate)
                exceptions++;

            if (submission.AgeDays > 2)
                exceptions++;

            return exceptions;
        }
    }

    private string DecisionReadinessLabel =>
        IsHistoricalSelection
            ? $"Governed outcome: {SelectedDecisionStatusText}"
            : DecisionExceptionCount switch
            {
                0 => "Ready with no exceptions",
                1 => "Ready with 1 exception",
                _ => $"Review {DecisionExceptionCount} exceptions"
            };

    private string DecisionConfidenceLabel =>
        IsHistoricalSelection
            ? "Audit history"
            : DecisionReadinessScore switch
            {
                >= 85 => "High confidence",
                >= 70 => "Moderate confidence",
                _ => "Additional review required"
            };

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        if (_isLoading)
            return;

        var selectedCommandId = _selectedItem?.SubmissionCommandId;
        _isLoading = true;

        try
        {
            var pendingResult = await QueryService.GetPendingAsync(
                _disposeCts.Token);
            var roleHistoryResult = await QueryService.GetRoleHistoryAsync(
                _disposeCts.Token);

            _items = pendingResult.Items
                .OrderByDescending(item => item.AgeDays)
                .ThenBy(item => item.SubmittedAtUtc)
                .ThenBy(item => item.ProjectCode)
                .ThenBy(item => item.TaskId)
                .ToList();

            _roleHistoryItems = roleHistoryResult.Items
                .OrderByDescending(item => item.SubmittedAtUtc)
                .ThenBy(item => item.ProjectCode)
                .ThenBy(item => item.TaskId)
                .ToList();

            _isAllProjects = pendingResult.IsAllProjects;
            _activeProjectCode = pendingResult.ActiveProjectCode;
            _hasLoaded = true;

            NormalizeFilters();
            ApplyFilter();

            var nextSelection = selectedCommandId.HasValue
                ? _visibleItems.FirstOrDefault(item =>
                    item.SubmissionCommandId == selectedCommandId.Value)
                : _visibleItems.FirstOrDefault();

            if (nextSelection is null)
            {
                ClearSelection();
            }
            else
            {
                await SelectSubmissionAsync(nextSelection, resetDecision: false);
            }
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component is being disposed.
        }
        catch (Exception ex)
        {
            await ShowToastAsync(
                "Verification Queue Failed",
                ex.Message,
                "e-toast-danger",
                "e-error toast-icons");
        }
        finally
        {
            _isLoading = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task SelectSubmissionAsync(
        TaskCompletionVerificationQueueItem item,
        bool resetDecision = true)
    {
        if (_isProcessing || _isDetailsLoading)
            return;

        _selectedItem = item;
        _selectedGovernance = null;
        _isDetailsLoading = true;

        if (resetDecision)
        {
            _decisionComment = string.Empty;
            _returnReasonCode =
                CompletionVerificationReasonCodes.AcceptanceCriteriaNotMet;
            _activeTab = VerificationWorkspaceTab.Checklist;
            _selectedDecision = VerificationDecisionOutcome.Approve;
        }

        try
        {
            _selectedDetails = IsHistoricalItem(item)
                ? await QueryService.GetRoleHistoryDetailsAsync(
                    item.SubmissionCommandId,
                    _disposeCts.Token)
                : await QueryService.GetDetailsAsync(
                    item.SubmissionCommandId,
                    _disposeCts.Token);

            if (_selectedDetails is null)
            {
                await ShowToastAsync(
                    "Submission Not Available",
                    IsHistoricalItem(item)
                        ? "The governed completion history could not be loaded."
                        : "The selected task is no longer waiting for verification.",
                    "e-toast-warning",
                    "e-warning toast-icons");
                return;
            }

            _selectedGovernance = await QueryService.GetGovernanceAsync(
                item.SubmissionCommandId,
                _disposeCts.Token);
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component is being disposed.
        }
        catch (Exception ex)
        {
            _selectedDetails = null;
            _selectedGovernance = null;

            await ShowToastAsync(
                "Verification Details Failed",
                ex.Message,
                "e-toast-danger",
                "e-error toast-icons");
        }
        finally
        {
            _isDetailsLoading = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task SubmitDecisionAsync(bool approve)
    {
        if (_selectedDetails is null)
            return;

        if (approve && !CanApproveDecision)
            return;

        if (!approve && !CanReturnDecision)
            return;

        if (_isAllProjects)
        {
            await ShowToastAsync(
                "Specific Project Required",
                "Select the task's specific project before applying a verification decision.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        var submission = _selectedDetails.Submission;

        if (!string.Equals(
                submission.ProjectCode,
                _activeProjectCode,
                StringComparison.OrdinalIgnoreCase))
        {
            await ShowToastAsync(
                "Project Context Changed",
                "Refresh the queue after selecting the correct project.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        _isProcessing = true;

        try
        {
            var commandId = Guid.NewGuid();
            ProgressCommandResult commandResult;

            if (approve)
            {
                commandResult = await CommandService.ApproveAsync(
                    new VerifyTaskCompletionCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = submission.TaskId,
                        ExpectedVersion = submission.ExecutionVersion,
                        VerificationComment = _decisionComment.Trim(),
                        Source = "TaskCompletionVerification.Workspace"
                    },
                    _disposeCts.Token);
            }
            else
            {
                commandResult = await CommandService.ReturnForReworkAsync(
                    new ReturnTaskForReworkCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = submission.TaskId,
                        ExpectedVersion = submission.ExecutionVersion,
                        ReasonCode = _returnReasonCode,
                        DecisionComment = _decisionComment.Trim(),
                        Source = "TaskCompletionVerification.Workspace"
                    },
                    _disposeCts.Token);
            }

            if (!commandResult.Succeeded)
            {
                await ShowToastAsync(
                    "Decision Not Applied",
                    BuildFailureMessage(commandResult),
                    commandResult.Code == ExecutionResultCodes.ConcurrencyConflict
                        ? "e-toast-warning"
                        : "e-toast-danger",
                    commandResult.Code == ExecutionResultCodes.ConcurrencyConflict
                        ? "e-warning toast-icons"
                        : "e-error toast-icons");

                await LoadAsync();
                return;
            }

            var successTitle = approve
                            ? commandResult.CurrentState ==
                        TaskExecutionState.Completed
                                    ? "Completion Verified"
                                    : "Approval Recorded"
                            : "Task Returned for Rework";

            var successMessage = commandResult.Message;

            _decisionComment = string.Empty;
            _selectedDecision = VerificationDecisionOutcome.Approve;
            _selectedItem = null;
            _selectedDetails = null;

            await LoadAsync();

            await ShowToastAsync(
                successTitle,
                successMessage,
                "e-toast-success",
                "e-success toast-icons");
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component is being disposed.
        }
        catch (Exception ex)
        {
            await ShowToastAsync(
                "Verification Decision Failed",
                ex.Message,
                "e-toast-danger",
                "e-error toast-icons");
        }
        finally
        {
            _isProcessing = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private Task OnSearchInput(InputEventArgs args)
    {
        _searchText = args.Value?.ToString() ?? string.Empty;
        ApplyFilter();
        return InvokeAsync(StateHasChanged);
    }

    private async Task SelectQueueViewAsync(VerificationQueueView view)
    {
        if (_queueView == view)
            return;

        var selectedCommandId = _selectedItem?.SubmissionCommandId;
        _queueView = view;
        NormalizeFilters();
        ApplyFilter();

        var selection = selectedCommandId.HasValue
            ? _visibleItems.FirstOrDefault(item =>
                item.SubmissionCommandId == selectedCommandId.Value)
            : null;

        selection ??= _visibleItems.FirstOrDefault();

        if (selection is not null &&
            _selectedItem?.SubmissionCommandId !=
            selection.SubmissionCommandId)
        {
            await SelectSubmissionAsync(selection);
        }
    }

    private void ToggleRefinePanel() =>
        _showRefinePanel = !_showRefinePanel;

    private void SelectDecision(VerificationDecisionOutcome outcome) =>
        _selectedDecision = outcome;

    private Task ConfirmDecisionAsync() =>
        SubmitDecisionAsync(IsApprovalSelected);

    private void OnProjectFilterChanged(
        ChangeEventArgs<string, VerificationFilterOption> args)
    {
        _projectFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private void OnPriorityFilterChanged(
        ChangeEventArgs<string, VerificationFilterOption> args)
    {
        _priorityFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private void OnAgeFilterChanged(
        ChangeEventArgs<string, VerificationFilterOption> args)
    {
        _ageFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private Task ClearFiltersAsync()
    {
        _searchText = string.Empty;
        _projectFilter = FilterAll;
        _priorityFilter = FilterAll;
        _ageFilter = FilterAll;
        _showRefinePanel = false;
        ApplyFilter();
        return InvokeAsync(StateHasChanged);
    }

    private void ApplyFilter()
    {
        IEnumerable<TaskCompletionVerificationQueueItem> query =
            QueueSourceItems;

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var search = _searchText.Trim();

            query = query.Where(item =>
                item.TaskName.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                item.ProjectCode.Contains(search, StringComparison.OrdinalIgnoreCase) ||
                item.TaskId.ToString().Contains(search, StringComparison.OrdinalIgnoreCase) ||
                item.SubmittedByUserId.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(
                _projectFilter,
                FilterAll,
                StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(item =>
                string.Equals(
                    item.ProjectCode,
                    _projectFilter,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(
                _priorityFilter,
                FilterAll,
                StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(item =>
                string.Equals(
                    item.Priority,
                    _priorityFilter,
                    StringComparison.OrdinalIgnoreCase));
        }

        query = _ageFilter switch
        {
            "0-2" => query.Where(item => item.AgeDays <= 2),
            "3-4" => query.Where(item => item.AgeDays is >= 3 and <= 4),
            "5+" => query.Where(item => item.AgeDays >= 5),
            _ => query
        };

        query = _queueView switch
        {
            VerificationQueueView.AtRisk => query.Where(IsAtRisk),
            VerificationQueueView.AssignedToMe or
            VerificationQueueView.All => query,
            _ => query
        };

        _visibleItems = query
            .OrderByDescending(item => item.AgeDays)
            .ThenBy(item => item.SubmittedAtUtc)
            .ToList();

        if (_selectedItem is not null &&
            _visibleItems.All(item =>
                item.SubmissionCommandId != _selectedItem.SubmissionCommandId))
        {
            ClearSelection();
        }
    }

    private void NormalizeFilters()
    {
        if (!ProjectOptions.Any(option =>
                string.Equals(
                    option.Value,
                    _projectFilter,
                    StringComparison.OrdinalIgnoreCase)))
        {
            _projectFilter = FilterAll;
        }
    }

    private void ClearSelection()
    {
        _selectedItem = null;
        _selectedDetails = null;
        _selectedGovernance = null;
        _decisionComment = string.Empty;
        _selectedDecision = VerificationDecisionOutcome.Approve;
    }

    private void SelectTab(VerificationWorkspaceTab tab) =>
        _activeTab = tab;

    private IReadOnlyList<VerificationChecklistItem> BuildChecklistItems()
    {
        if (_selectedDetails is null)
            return Array.Empty<VerificationChecklistItem>();

        var submission = _selectedDetails.Submission;

        return
        [
            new(
                "Completion progress validated",
                "Submitted progress must represent complete delivery.",
                submission.Progress >= 100m),
            new(
                "Work logs recorded",
                "The task must contain submitted work before closure.",
                submission.Work > 0m),
            new(
                "Resource delivery confirmed",
                "At least one active resource allocation supports the submission.",
                submission.AssignedResourceCount > 0 &&
                _selectedDetails.Assignments.Count > 0),
            new(
                "Dependency context captured",
                "The verification submission exposes its predecessor count.",
                submission.DependencyCount >= 0),
            new(
                "Progress notes reviewed",
                "The completion narrative should describe delivered work.",
                !string.IsNullOrWhiteSpace(submission.ProgressNotes)),
            new(
                "Submission comment reviewed",
                "The submitter's completion statement is available for audit.",
                !string.IsNullOrWhiteSpace(submission.SubmissionComment))
        ];
    }

    private static bool IsCoreReviewReady(
        TaskCompletionVerificationQueueItem item) =>
        item.Progress >= 100m &&
        item.Work > 0m &&
        item.AssignedResourceCount > 0;

    private static bool IsAtRisk(
        TaskCompletionVerificationQueueItem item) =>
        item.IsPastTaskFinishDate ||
        item.AgeDays > 2 ||
        string.Equals(item.Priority, "High", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(item.Priority, "Critical", StringComparison.OrdinalIgnoreCase);

    private bool IsHistoricalItem(
        TaskCompletionVerificationQueueItem item) =>
        _items.All(active =>
            active.SubmissionCommandId != item.SubmissionCommandId) &&
        _roleHistoryItems.Any(historyItem =>
            historyItem.SubmissionCommandId == item.SubmissionCommandId);

    private string GetQueueRowCss(
        TaskCompletionVerificationQueueItem item)
    {
        var css = item.IsPastTaskFinishDate
            ? "verification-ledger-row overdue"
            : "verification-ledger-row within-target";

        if (_selectedItem?.SubmissionCommandId == item.SubmissionCommandId)
            css += " selected";

        if (IsHistoricalItem(item))
            css += " history";

        return css;
    }

    private string GetQueueViewCss(VerificationQueueView view) =>
        _queueView == view ? "active" : string.Empty;

    private string GetRefineButtonCss() =>
        _showRefinePanel
            ? "verification-refine-button active"
            : "verification-refine-button";

    private string GetDecisionOptionCss(VerificationDecisionOutcome outcome)
    {
        var css = outcome == VerificationDecisionOutcome.Approve
            ? "verification-verdict-option approve"
            : "verification-verdict-option return";

        if (_selectedDecision == outcome)
            css += " selected";

        return css;
    }

    private static int GetQueueReadinessCount(
        TaskCompletionVerificationQueueItem item)
    {
        var completed = 0;

        if (item.Progress >= 100m)
            completed++;

        if (item.Work > 0m)
            completed++;

        if (item.AssignedResourceCount > 0)
            completed++;

        return completed;
    }

    private string ProjectFilterSummary =>
        string.Equals(_projectFilter, FilterAll, StringComparison.OrdinalIgnoreCase)
            ? "All"
            : _projectFilter;

    private string PriorityFilterSummary =>
        string.Equals(_priorityFilter, FilterAll, StringComparison.OrdinalIgnoreCase)
            ? "All"
            : _priorityFilter;

    private string AgeFilterSummary =>
        _ageFilter switch
        {
            "0-2" => "0–2 days",
            "3-4" => "3–4 days",
            "5+" => "5+ days",
            _ => "Any"
        };

    private string ConfirmDecisionText =>
        _isProcessing
            ? "Applying Decision..."
            : IsApprovalSelected
                ? "Confirm Approval"
                : "Confirm Return";

    private string ConfirmButtonCss =>
        IsApprovalSelected
            ? "verification-confirm-button approve"
            : "verification-confirm-button return";

    private string OutcomeTargetState =>
        IsApprovalSelected ? "Completed" : "Executing";

    private string OutcomePrimaryImpact =>
        IsApprovalSelected
            ? "Project progress will recalculate"
            : "Task delivery will resume";

    private string OutcomeSecondaryImpact =>
        IsApprovalSelected
            ? "Immutable completion audit event"
            : "Rework reason recorded in audit";

    private string ReviewAttentionText
    {
        get
        {
            if (_selectedDetails is null)
                return "Select a task to evaluate reviewer attention.";

            if (IsHistoricalSelection)
                return "This request is available for governed follow-up and audit.";

            var submission = _selectedDetails.Submission;

            if (submission.IsPastTaskFinishDate)
                return "Schedule delay requires acknowledgement";

            if (submission.AgeDays > 2)
                return "Review SLA is beyond the two-day target";

            if (!IsSelectedReviewReady)
                return "One or more completion controls require review";

            return "No material exception requires acknowledgement";
        }
    }

    private static string GetAgeBadgeCss(
        TaskCompletionVerificationQueueItem item) => item.AgeDays switch
        {
            >= 5 => "verification-age-badge critical",
            >= 3 => "verification-age-badge warning",
            _ => "verification-age-badge normal"
        };

    private string GetTabCss(VerificationWorkspaceTab tab) =>
        tab == _activeTab ? "active" : string.Empty;

    private static string GetScheduleVarianceText(
        TaskCompletionVerificationQueueItem item)
    {
        if (!item.EndDate.HasValue)
            return "No finish date";

        var days = (DateTime.Today - item.EndDate.Value.Date).Days;

        if (days > 0)
            return $"{days} day(s) past finish";

        if (days == 0)
            return "Due today";

        return $"{Math.Abs(days)} day(s) remaining";
    }

    private string GetReadinessRingStyle() =>
        $"--verification-readiness:{DecisionReadinessScore};";

    private string GetAssuranceProgressStyle() =>
        ChecklistItems.Count == 0
            ? "width:0%;"
            : $"width:{ChecklistCompleted * 100d / ChecklistItems.Count:0.##}%;";

    private static string FormatDate(DateTime? value) =>
        value.HasValue
            ? value.Value.ToString("dd MMM yyyy")
            : "—";

    private static string FormatDateTime(DateTime value) =>
        value.ToLocalTime().ToString("dd MMM yyyy HH:mm");

    private static string FormatOptionalDateTime(DateTime? value) =>
        value.HasValue
            ? FormatDateTime(value.Value)
            : "No later decision recorded";

    private static string FormatCompactDate(DateTime value) =>
        value.ToLocalTime().ToString("dd MMM HH:mm");

    private static string GetWorkflowDecisionLabel(string? actionCode) =>
        actionCode?.Trim() switch
        {
            "1" => "Approved",
            "2" => "Returned for rework",
            "0" => "Submitted",
            _ => "Workflow activity"
        };

    private static string GetWorkflowDecisionIcon(string? actionCode) =>
        actionCode?.Trim() switch
        {
            "1" => "✓",
            "2" => "↩",
            "0" => "◆",
            _ => "•"
        };

    private static string GetWorkflowDecisionCss(string? actionCode) =>
        actionCode?.Trim() switch
        {
            "1" => "approved",
            "2" => "returned",
            "0" => "submitted",
            _ => "activity"
        };


    private static string FormatDecimal(object? value)
    {
        if (value is null || value is DBNull)
            return "0.0";

        return Convert.ToDecimal(
                value,
                System.Globalization.CultureInfo.InvariantCulture)
            .ToString("N1");
    }

    private static string DisplayText(
        string? value,
        string fallback) =>
        string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();

    private static string GetInitials(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "NA";

        var parts = value
            .Split(
                ' ',
                StringSplitOptions.RemoveEmptyEntries |
                StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
        {
            return parts[0].Length >= 2
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();
        }

        return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    private static string BuildFailureMessage(
        ProgressCommandResult result)
    {
        var issues = result.Issues
            .Where(issue => issue.IsBlocking)
            .Select(issue => issue.Message)
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        return issues.Length == 0
            ? result.Message
            : $"{result.Message} {string.Join(" ", issues)}";
    }

    private async Task ShowToastAsync(
        string title,
        string content,
        string cssClass,
        string icon)
    {
        if (_toast is null)
            return;

        await _toast.ShowAsync(
            new ToastModel
            {
                Title = title,
                Content = content,
                CssClass = cssClass,
                Icon = icon,
                ShowCloseButton = true
            });
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposeCts.IsCancellationRequested)
            await _disposeCts.CancelAsync();

        _disposeCts.Dispose();
    }

    private enum VerificationWorkspaceTab
    {
        Checklist,
        Evidence,
        History,
        TaskDetails,
        Comments
    }

    private enum VerificationQueueView
    {
        AssignedToMe,
        AtRisk,
        All
    }

    private enum VerificationDecisionOutcome
    {
        Approve,
        ReturnForRework
    }

    private sealed record VerificationReasonOption(
        string Code,
        string Name);

    private sealed record VerificationFilterOption(
        string Text,
        string Value);

    private sealed record VerificationTabOption(
        string Icon,
        string Text,
        VerificationWorkspaceTab Value);

    private sealed record VerificationChecklistItem(
        string Title,
        string Description,
        bool Passed);
}
