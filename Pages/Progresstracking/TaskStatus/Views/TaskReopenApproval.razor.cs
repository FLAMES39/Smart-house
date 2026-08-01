using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using Syncfusion.Blazor.DropDowns;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Progresstracking.TaskReopenApproval;

public partial class TaskReopenApproval : IAsyncDisposable
{
    private readonly CancellationTokenSource _disposeCts = new();

    [Inject]
    private ITaskReopenQueryService QueryService { get; set; } = default!;

    [Inject]
    private ITaskReopenWorkflowService WorkflowService { get; set; } = default!;

    private SfToast? _toast;
    private bool _isLoading;
    private bool _isProcessing;
    private bool _hasLoaded;
    private bool _decisionApprove = true;
    private ReopenQueueView _activeQueueView = ReopenQueueView.MyQueue;
    private string _searchText = string.Empty;
    private string _projectFilter = FilterAll;
    private string _roleFilter = FilterAll;
    private string _impactFilter = FilterAll;
    private string _ageFilter = FilterAll;
    private string _decisionComment = string.Empty;
    private string _validationMessage = string.Empty;
    private List<TaskReopenRequestRow> _myQueueRows = [];
    private List<TaskReopenRequestRow> _actionedRows = [];
    private List<TaskReopenRequestRow> _rows = [];
    private List<TaskReopenRequestRow> _filteredRows = [];
    private TaskReopenRequestRow? _selected;
    private TaskReopenApprovalDetails? _details;
    private bool _isLoadingDetails;
    private CancellationTokenSource? _detailsLoadCts;
    private long _detailsLoadVersion;

    private const string FilterAll = "All";

    private static IReadOnlyList<ReopenFilterOption> ImpactOptions { get; } =
    [
        new("All impact levels", FilterAll),
        new("Low impact (< 10%)", "Low"),
        new("Medium impact (10–24.99%)", "Medium"),
        new("High impact (25%+)", "High")
    ];

    private static IReadOnlyList<ReopenFilterOption> AgeOptions { get; } =
    [
        new("All request ages", FilterAll),
        new("0–2 days", "0-2"),
        new("3–4 days", "3-4"),
        new("5+ days", "5+")
    ];

    private IReadOnlyList<ReopenFilterOption> ProjectOptions =>
        BuildDistinctOptions(
            "All projects",
            _rows.Select(row => row.ProjectCode),
            value => $"Project {value}");

    private IReadOnlyList<ReopenFilterOption> RoleOptions =>
        BuildDistinctOptions(
            "All workflow roles",
            _rows.Select(row =>
                string.IsNullOrWhiteSpace(row.CurrentRoleName)
                    ? row.CurrentRoleCode
                    : row.CurrentRoleName),
            value => value);

    private bool IsMyQueue =>
        _activeQueueView == ReopenQueueView.MyQueue;

    private int PendingCount => _myQueueRows.Count;

    private int AwaitingMyRoleCount => _myQueueRows.Count;

    private int HighImpactCount =>
        _myQueueRows.Count(row => GetProgressReduction(row) >= 25m);

    private int EscalatedCount =>
        _myQueueRows.Count(row => GetRequestAgeDays(row) >= 3);

    private double AverageAge =>
        _myQueueRows.Count == 0
            ? 0d
            : _myQueueRows.Average(row => (double)GetRequestAgeDays(row));

    private double WorkflowCompliance =>
        _myQueueRows.Count == 0
            ? 100d
            : (_myQueueRows.Count(row => GetRequestAgeDays(row) <= 2) * 100d) /
              _myQueueRows.Count;

    private int ActiveFilterCount =>
        (string.IsNullOrWhiteSpace(_searchText) ? 0 : 1) +
        (string.Equals(_projectFilter, FilterAll, StringComparison.OrdinalIgnoreCase) ? 0 : 1) +
        (string.Equals(_roleFilter, FilterAll, StringComparison.OrdinalIgnoreCase) ? 0 : 1) +
        (string.Equals(_impactFilter, FilterAll, StringComparison.OrdinalIgnoreCase) ? 0 : 1) +
        (string.Equals(_ageFilter, FilterAll, StringComparison.OrdinalIgnoreCase) ? 0 : 1);

    private string QueueHeading =>
        IsMyQueue ? "Approval Inbox" : "Actioned Requests";

    private string QueueEmptyTitle =>
        IsMyQueue ? "No requests are waiting" : "No actioned requests";

    private string QueueEmptyDescription =>
        IsMyQueue
            ? "Your current workflow role has no matching completed-task reopen requests."
            : "Requests you approve, reject or supersede will remain available here for governed follow-up.";

    private decimal ProgressReduction =>
        _details?.ProgressReduction ??
        (_selected is null ? 0m : GetProgressReduction(_selected));

    private bool DecisionDisabled =>
        !IsMyQueue ||
        _selected is null ||
        _details is null ||
        !_details.CanCurrentUserAction ||
        _isLoadingDetails ||
        _isProcessing ||
        _decisionComment.Trim().Length < 5;

    protected override Task OnInitializedAsync() => LoadAsync();

    private async Task LoadAsync()
    {
        if (_isLoading)
            return;

        var selectedRequestNo = _selected?.RequestNo;
        _isLoading = true;

        try
        {
            var myQueueTask = QueryService.GetPendingForCurrentApproverAsync(
                _disposeCts.Token);

            var actionedTask = QueryService.GetActionedByCurrentUserAsync(
                _disposeCts.Token);

            await Task.WhenAll(myQueueTask, actionedTask);

            _myQueueRows = (await myQueueTask)
                .OrderByDescending(row => row.RequestedAtUtc)
                .ThenBy(row => row.RequestNo)
                .ToList();

            _actionedRows = (await actionedTask)
                .OrderByDescending(row => row.RequestedAtUtc)
                .ThenBy(row => row.RequestNo)
                .ToList();

            _rows = (IsMyQueue ? _myQueueRows : _actionedRows).ToList();

            _hasLoaded = true;
            NormalizeFilters();
            ApplyFilter();

            var nextSelection = !string.IsNullOrWhiteSpace(selectedRequestNo)
                ? _filteredRows.FirstOrDefault(row =>
                    string.Equals(
                        row.RequestNo,
                        selectedRequestNo,
                        StringComparison.OrdinalIgnoreCase))
                : _filteredRows.FirstOrDefault();

            if (nextSelection is null)
            {
                ClearSelection();
            }
            else
            {
                await SelectRequestAsync(
                    nextSelection,
                    resetDecision: false);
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
                "Reopen Queue Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isLoading = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private Task OnSearchInput(InputEventArgs args)
    {
        _searchText = args.Value?.ToString() ?? string.Empty;
        ApplyFilter();
        return InvokeAsync(StateHasChanged);
    }

    private async Task SelectQueueViewAsync(ReopenQueueView view)
    {
        if (_activeQueueView == view || _isLoading || _isProcessing)
            return;

        _activeQueueView = view;
        ResetQueueFilters();
        ClearSelection();
        await LoadAsync();
    }

    private Task ClearFiltersAsync()
    {
        ResetQueueFilters();
        ApplyFilter();
        return InvokeAsync(StateHasChanged);
    }

    private void ResetQueueFilters()
    {
        _searchText = string.Empty;
        _projectFilter = FilterAll;
        _roleFilter = FilterAll;
        _impactFilter = FilterAll;
        _ageFilter = FilterAll;
    }

    private async Task OnDecisionCommentInput(TextAreaInputEventArgs args)
    {
        _decisionComment = args.Value ?? string.Empty;

        if (_decisionComment.Length > 2000)
            _decisionComment = _decisionComment[..2000];

        _validationMessage = string.Empty;

        await InvokeAsync(StateHasChanged);
    }
    private void OnProjectFilterChanged(
        ChangeEventArgs<string, ReopenFilterOption> args)
    {
        _projectFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private void OnRoleFilterChanged(
        ChangeEventArgs<string, ReopenFilterOption> args)
    {
        _roleFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private void OnImpactFilterChanged(
        ChangeEventArgs<string, ReopenFilterOption> args)
    {
        _impactFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }

    private void OnAgeFilterChanged(
        ChangeEventArgs<string, ReopenFilterOption> args)
    {
        _ageFilter = string.IsNullOrWhiteSpace(args.Value)
            ? FilterAll
            : args.Value;
        ApplyFilter();
    }
    private static string FormatOverviewDate(DateTime? value)
    {
        if (!value.HasValue)
            return "—";

        var date = value.Value.Kind == DateTimeKind.Utc
            ? value.Value.ToLocalTime()
            : value.Value;

        return date.ToString(
            "dd MMM yyyy",
            System.Globalization.CultureInfo.InvariantCulture);
    }

    private static string FormatDurationDays(decimal value)
    {
        return value > 0m
            ? $"{value:N2} days"
            : "—";
    }
    private void ApplyFilter()
    {
        IEnumerable<TaskReopenRequestRow> query = _rows;

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var value = _searchText.Trim();

            query = query.Where(row =>
                row.RequestNo.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.ProjectCode.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.TaskName.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.TaskId.ToString().Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.RequestedByUserId.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.CurrentRoleCode.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.CurrentRoleName.Contains(value, StringComparison.OrdinalIgnoreCase) ||
                row.RequestStatus.Contains(value, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(
                _projectFilter,
                FilterAll,
                StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                string.Equals(
                    row.ProjectCode,
                    _projectFilter,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(
                _roleFilter,
                FilterAll,
                StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                string.Equals(
                    row.CurrentRoleCode,
                    _roleFilter,
                    StringComparison.OrdinalIgnoreCase) ||
                string.Equals(
                    row.CurrentRoleName,
                    _roleFilter,
                    StringComparison.OrdinalIgnoreCase));
        }

        query = _impactFilter switch
        {
            "Low" => query.Where(row => GetProgressReduction(row) < 10m),
            "Medium" => query.Where(row =>
                GetProgressReduction(row) is >= 10m and < 25m),
            "High" => query.Where(row => GetProgressReduction(row) >= 25m),
            _ => query
        };

        query = _ageFilter switch
        {
            "0-2" => query.Where(row => GetRequestAgeDays(row) <= 2),
            "3-4" => query.Where(row =>
                GetRequestAgeDays(row) is >= 3 and <= 4),
            "5+" => query.Where(row => GetRequestAgeDays(row) >= 5),
            _ => query
        };

        _filteredRows = query
            .OrderByDescending(row => row.RequestedAtUtc)
            .ThenBy(row => row.RequestNo)
            .ToList();

        if (_selected is not null &&
            _filteredRows.All(row =>
                !string.Equals(
                    row.RequestNo,
                    _selected.RequestNo,
                    StringComparison.OrdinalIgnoreCase)))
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

        if (!RoleOptions.Any(option =>
                string.Equals(
                    option.Value,
                    _roleFilter,
                    StringComparison.OrdinalIgnoreCase)))
        {
            _roleFilter = FilterAll;
        }
    }

    private async Task SelectRequestAsync(
        TaskReopenRequestRow row,
        bool resetDecision = true)
    {
        ArgumentNullException.ThrowIfNull(row);

        _selected = row;

        if (resetDecision)
        {
            _decisionApprove = true;
            _decisionComment = string.Empty;
            _validationMessage = string.Empty;
        }

        await LoadSelectedDetailsAsync(row.RequestNo);
    }

    private async Task LoadSelectedDetailsAsync(string requestNo)
    {
        if (string.IsNullOrWhiteSpace(requestNo))
        {
            _details = null;
            return;
        }

        var nextCts = CancellationTokenSource.CreateLinkedTokenSource(
            _disposeCts.Token);

        var previousCts = Interlocked.Exchange(
            ref _detailsLoadCts,
            nextCts);

        previousCts?.Cancel();

        var loadVersion = Interlocked.Increment(
            ref _detailsLoadVersion);

        _isLoadingDetails = true;
        _details = null;
        await InvokeAsync(StateHasChanged);

        try
        {
            var details = IsMyQueue
                ? await QueryService.GetApprovalDetailsAsync(
                    requestNo,
                    nextCts.Token)
                : await QueryService.GetActionedRequestDetailsAsync(
                    requestNo,
                    nextCts.Token);

            if (loadVersion != Volatile.Read(ref _detailsLoadVersion) ||
                nextCts.IsCancellationRequested ||
                !string.Equals(
                    _selected?.RequestNo,
                    requestNo,
                    StringComparison.OrdinalIgnoreCase))
            {
                return;
            }

            _details = details;

            if (details is null)
            {
                _validationMessage = IsMyQueue
                    ? "The selected request is no longer pending for your workflow role."
                    : "The selected request is not available in your governed action history.";

                await ShowToastAsync(
                    "Request Changed",
                    _validationMessage,
                    "e-toast-warning");
            }
            else
            {
                _selected = details.Request;
            }
        }
        catch (OperationCanceledException)
            when (nextCts.IsCancellationRequested ||
                  _disposeCts.IsCancellationRequested)
        {
            // A newer selection replaced this load, or the page is disposing.
        }
        catch (Exception ex)
        {
            _details = null;

            await ShowToastAsync(
                "Request Details Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            if (loadVersion == Volatile.Read(ref _detailsLoadVersion))
                _isLoadingDetails = false;

            Interlocked.CompareExchange(
                ref _detailsLoadCts,
                null,
                nextCts);

            nextCts.Dispose();

            await InvokeAsync(StateHasChanged);
        }
    }

    private void ClearSelection()
    {
        Interlocked.Increment(ref _detailsLoadVersion);

        var detailsCts = Interlocked.Exchange(
            ref _detailsLoadCts,
            null);

        detailsCts?.Cancel();

        _selected = null;
        _details = null;
        _isLoadingDetails = false;
        _decisionApprove = true;
        _decisionComment = string.Empty;
        _validationMessage = string.Empty;
    }

    private Task SetDecisionAsync(bool approve)
    {
        if (_isProcessing)
            return Task.CompletedTask;

        _decisionApprove = approve;
        _validationMessage = string.Empty;

        return InvokeAsync(StateHasChanged);
    }
    private Task DecideAsync(bool approve)
    {
        _decisionApprove = approve;
        return ApplyDecisionAsync(approve);
    }

    private async Task ApplyDecisionAsync(bool approve)
    {
        if (!IsMyQueue ||
            _selected is null ||
            _details is null ||
            !_details.CanCurrentUserAction ||
            _isProcessing)
        {
            return;
        }

        var comment = _decisionComment.Trim();

        if (comment.Length < 5)
        {
            _validationMessage =
                "Provide an auditable decision comment of at least 5 characters.";

            await ShowToastAsync(
                "Comment Required",
                _validationMessage,
                "e-toast-warning");
            return;
        }

        _isProcessing = true;
        _validationMessage = string.Empty;

        try
        {
            var decisionId = Guid.NewGuid();

            var decisionResult = await WorkflowService.DecideAsync(
                new TaskReopenDecisionCommand
                {
                    DecisionId = decisionId,
                    CorrelationId = decisionId,
                    RequestNo = _selected.RequestNo,
                    Approve = approve,
                    Comment = comment,
                    Source = "TaskReopenApproval.Workspace"
                },
                _disposeCts.Token);

            if (!decisionResult.Succeeded &&
                !string.Equals(
                    decisionResult.Status,
                    "Advanced",
                    StringComparison.OrdinalIgnoreCase))
            {
                _validationMessage = decisionResult.Message;

                await ShowToastAsync(
                    "Decision Not Applied",
                    decisionResult.Message,
                    "e-toast-danger");
                return;
            }

            var successTitle = decisionResult.TaskWasReopened
                ? "Task Reopened"
                : approve
                    ? "Approval Recorded"
                    : "Request Rejected";

            var successMessage = decisionResult.Message;

            ClearSelection();
            await LoadAsync();

            await ShowToastAsync(
                successTitle,
                successMessage,
                "e-toast-success");
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component is being disposed.
        }
        catch (Exception ex)
        {
            await ShowToastAsync(
                "Decision Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isProcessing = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private static IReadOnlyList<ReopenFilterOption> BuildDistinctOptions(
        string allText,
        IEnumerable<string> values,
        Func<string, string> textFactory)
    {
        var options = new List<ReopenFilterOption>
        {
            new(allText, FilterAll)
        };

        options.AddRange(
            values
                .Select(value => value?.Trim() ?? string.Empty)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .Select(value => new ReopenFilterOption(
                    textFactory(value),
                    value)));

        return options;
    }

    private string GetQueueTabCss(ReopenQueueView view) =>
        _activeQueueView == view ? "active" : string.Empty;

    private string GetRequestCardCss(TaskReopenRequestRow row)
    {
        var css = "reopen-request-card";

        if (string.Equals(
                _selected?.RequestNo,
                row.RequestNo,
                StringComparison.OrdinalIgnoreCase))
        {
            css += " selected";
        }

        return css;
    }

    private static string GetRequestStatusCss(TaskReopenRequestRow row)
    {
        var status = row.RequestStatus?.Trim().ToLowerInvariant() ?? string.Empty;

        return status switch
        {
            "approved" => "reopen-status-badge approved",
            "rejected" => "reopen-status-badge rejected",
            "superseded" => "reopen-status-badge superseded",
            _ => "reopen-status-badge pending"
        };
    }

    private static string GetAgeBadgeCss(TaskReopenRequestRow row) =>
        GetRequestAgeDays(row) switch
        {
            >= 5 => "reopen-age-badge critical",
            >= 3 => "reopen-age-badge warning",
            _ => "reopen-age-badge normal"
        };

    private string GetDecisionChoiceCss(bool approve)
    {
        var css = approve
            ? "approve"
            : "reject";

        if (_decisionApprove == approve)
            css += " selected";

        return css;
    }

    private static int GetRequestAgeDays(TaskReopenRequestRow row) =>
        Math.Max(
            0,
            (int)(DateTime.UtcNow - row.RequestedAtUtc).TotalDays);

    private static decimal GetProgressReduction(TaskReopenRequestRow row) =>
        Math.Max(0m, row.PreviousProgress - row.TargetProgress);

    private static string GetProgressWidth(decimal progress) =>
        $"width:{Math.Clamp(progress, 0m, 100m):0.##}%;";

    private static string DisplayText(
        string? value,
        string fallback) =>
        string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();

    private static string FormatDateTime(DateTime value) =>
        value.ToLocalTime().ToString("dd MMM yyyy HH:mm");

    private static string FormatOptionalDate(DateTime? value) =>
        value.HasValue
            ? value.Value.ToLocalTime().ToString("dd MMM yyyy")
            : "—";

    private static string FormatOptionalDateTime(DateTime? value) =>
        value.HasValue
            ? value.Value.ToLocalTime().ToString("dd MMM yyyy HH:mm")
            : "—";

    private static string FormatScheduleImpact(decimal? value) =>
        value.HasValue
            ? $"+{value.Value:N2} days"
            : "Review required";

    private static string GetMemberInitials(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "NA";

        var parts = value.Split(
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

    private static string GetDecisionTimelineCss(
        TaskReopenDecisionTimelineItem item) =>
        $"reopen-decision-entry {item.CssClass}";

    private async Task ShowToastAsync(
        string title,
        string content,
        string cssClass)
    {
        if (_toast is null)
            return;

        await _toast.ShowAsync(
            new ToastModel
            {
                Title = title,
                Content = content,
                CssClass = cssClass,
                ShowCloseButton = true
            });
    }

    public async ValueTask DisposeAsync()
    {
        Interlocked.Increment(ref _detailsLoadVersion);

        var detailsCts = Interlocked.Exchange(
            ref _detailsLoadCts,
            null);

        detailsCts?.Cancel();

        if (!_disposeCts.IsCancellationRequested)
            await _disposeCts.CancelAsync();

        _disposeCts.Dispose();
    }

    private sealed record ReopenFilterOption(
        string Text,
        string Value);

    private enum ReopenQueueView
    {
        MyQueue,
        AllRequests
    }
}
