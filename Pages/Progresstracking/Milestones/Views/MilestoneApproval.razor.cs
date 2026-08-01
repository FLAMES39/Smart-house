using Microsoft.AspNetCore.Components;

using Microsoft.AspNetCore.Components;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;
//using SmartHouse.Pages.Progresstracking.Milestones.Dtos.Workflow;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using System.Globalization;
using System.Reflection;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using Syncfusion.Blazor.Popups;

namespace SmartHouse.Pages.Progresstracking.Milestones.Views;

public partial class MilestoneApprovalBase : ComponentBase, IAsyncDisposable
{
    [Inject] protected IMilestoneWorkflowService MilestoneWorkflowService { get; set; } = default!;
    protected List<MilestoneWorkflowRequestRow> FilteredRequests { get; private set; } = new();
    [Parameter] public bool Visible { get; set; }

    [Parameter] public EventCallback<bool> VisibleChanged { get; set; }

    [Parameter] public EventCallback OnDecisionCompleted { get; set; }

    [Parameter] public EventCallback OnClosed { get; set; }

    protected SfToast? ToastRef;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;

    protected SfDialog? ApprovalInboxDialog;
    protected SfDialog? ApprovalReviewDialog;

    private IDisposable? _locationChangingRegistration;
    private bool _isDisposing;
    protected bool InternalVisible { get; set; }
    private bool _loadAfterRender;
    protected bool IsLoading { get; set; }

    protected bool ShowReviewDialog { get; set; }

    protected string? ActiveReviewRequestNo { get; set; }
    protected string ProjectFilter { get; set; } = "All";
    protected DateTime? SubmittedDateFilter { get; set; }
    protected string SearchText { get; set; } = string.Empty;

    protected string ActiveTab { get; set; } = ApprovalTabs.All;

    protected string RequestTypeFilter { get; set; } = "All";

    protected string StatusFilter { get; set; } = "All";

    protected string CurrentRoleCode { get; set; } = string.Empty;

    protected MilestoneWorkflowRequestRow? SelectedRequest { get; set; }

    protected List<MilestoneWorkflowRequestRow> Requests { get; set; } = new();

    private bool _lastVisibleState;

    protected int PendingCount => Requests.Count;

    protected int CriticalCount => Requests.Count(row => GetAgeHours(row) >= 24);

    protected int WaitingTodayCount => Requests.Count(row => row.RequestDate.Date == DateTime.Today);

    protected string CurrentRoleText =>
        string.IsNullOrWhiteSpace(CurrentRoleCode)
            ? "Workflow Approver"
            : CurrentRoleCode;
    protected IReadOnlyList<ApprovalFilterOption> ProjectOptions
    {
        get
        {
            var options = new List<ApprovalFilterOption>
        {
            new("All", "All")
        };

            var projects = Requests
                .Select(row => SafeText(row.ProjectId, string.Empty))
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .Select(value => new ApprovalFilterOption(value, value));

            options.AddRange(projects);

            return options;
        }
    }

    private void RebuildFilteredRequests()
    {
        IEnumerable<MilestoneWorkflowRequestRow> query = Requests;

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.Trim();

            query = query.Where(row =>
                Contains(row.RequestNo, search) ||
                Contains(row.ProjectId, search) ||
                Contains(row.MilestoneCode, search) ||
                Contains(row.MilestoneName, search) ||
                Contains(row.RequestType, search) ||
                Contains(row.PreparedBy, search) ||
                Contains(row.CurrentRoleCode, search));
        }

        if (!RequestTypeFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                NormalizedRequestType(row.RequestType)
                    .Equals(NormalizedRequestType(RequestTypeFilter), StringComparison.OrdinalIgnoreCase));
        }

        if (!ProjectFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                string.Equals(row.ProjectId, ProjectFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!StatusFilter.Equals("All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                string.Equals(row.Status, StatusFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (SubmittedDateFilter.HasValue)
        {
            query = query.Where(row =>
                row.RequestDate.Date == SubmittedDateFilter.Value.Date);
        }

        if (ActiveTab.Equals(ApprovalTabs.HighPriority, StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(row =>
                GetAgeHours(row) >= 24 ||
                NormalizedRequestType(row.RequestType).Equals("Completion", StringComparison.OrdinalIgnoreCase));
        }

        FilteredRequests = query
            .OrderByDescending(GetAgeHours)
            .ThenByDescending(row => row.RequestDate)
            .ToList();

        if (SelectedRequest is null ||
            !FilteredRequests.Any(x => x.RequestNo.Equals(SelectedRequest.RequestNo, StringComparison.OrdinalIgnoreCase)))
        {
            SelectedRequest = FilteredRequests.FirstOrDefault();
        }
    }
    protected MilestoneWorkflowRequestRow? DetailsRequest => SelectedRequest ?? FilteredRequests.FirstOrDefault();
    protected IReadOnlyList<ApprovalFilterOption> RequestTypeOptions { get; } =
        new List<ApprovalFilterOption>
        {
            new("All", "Request Type"),
            new("TaskLink", "Task Link"),
            new("TaskRemoval", "Task Removal"),
            new("Completion", "Completion"),
            new("Reopen", "Reopen")
        };

    protected IReadOnlyList<ApprovalFilterOption> StatusOptions { get; } =
        new List<ApprovalFilterOption>
        {
            new("All", "Status"),
            new("0", "Pending Approval"),
            new("1", "Approved"),
            new("2", "Rejected"),
            new("3", "Cancelled")
        };

    protected override void OnParametersSet()
    {
        if (Visible && !_lastVisibleState)
        {
            _lastVisibleState = true;
            InternalVisible = true;

            ResetFilters();

            IsLoading = true;
            Requests.Clear();
            SelectedRequest = null;

            _loadAfterRender = true;
            return;
        }

        if (!Visible && _lastVisibleState)
        {
            _lastVisibleState = false;
            InternalVisible = false;
            ShowReviewDialog = false;
            ActiveReviewRequestNo = null;
        }
    }
    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!_loadAfterRender)
            return;

        _loadAfterRender = false;

        await LoadAsync();

        await InvokeAsync(StateHasChanged);
    }

    protected async Task RefreshAsync()
    {
        await LoadAsync();
    }
    protected async Task LoadAsync()
    {
        IsLoading = true;

        try
        {
            var access = await MilestoneWorkflowService.GetCurrentApprovalAccessAsync();

            CurrentRoleCode = access.CurrentRoleCode ?? string.Empty;

            Requests = access.PendingRequests
            .OrderByDescending(row => row.RequestDate)
            .ThenByDescending(row => row.AutoNumber)
            .ToList();

            RebuildFilteredRequests();
        }
        catch (Exception ex)
        {
            Requests.Clear();
            SelectedRequest = null;

            await ShowToastAsync(
                "Milestone Approvals",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            IsLoading = false;
        }
    }
    protected async Task CloseAsync()
    {
        ShowReviewDialog = false;
        ActiveReviewRequestNo = null;

        InternalVisible = false;
        _lastVisibleState = false;

        await VisibleChanged.InvokeAsync(false);
        await OnClosed.InvokeAsync();
    }
    private async Task CloseDialogsSilentlyAsync()
    {
        ShowReviewDialog = false;
        ActiveReviewRequestNo = null;

        InternalVisible = false;
        _lastVisibleState = false;

        if (ApprovalReviewDialog is not null)
        {
            try
            {
                await ApprovalReviewDialog.HideAsync();
            }
            catch
            {
                // Ignore dialog cleanup failure.
            }
        }

        if (ApprovalInboxDialog is not null)
        {
            try
            {
                await ApprovalInboxDialog.HideAsync();
            }
            catch
            {
                // Ignore dialog cleanup failure.
            }
        }
    }
    public ValueTask DisposeAsync()
    {
        if (_isDisposing)
            return ValueTask.CompletedTask;

        _isDisposing = true;

        _locationChangingRegistration?.Dispose();

        ShowReviewDialog = false;
        ActiveReviewRequestNo = null;
        InternalVisible = false;
        _lastVisibleState = false;

        return ValueTask.CompletedTask;
    }

    protected void OnSearchChanged(InputEventArgs args)
    {
        SearchText = args?.Value?.ToString() ?? string.Empty;
        RebuildFilteredRequests();
    }
    protected void SetTab(string tab)
    {
        ActiveTab = tab;
        RebuildFilteredRequests();
    }

    protected string GetTabCss(string tab)
    {
        return ActiveTab.Equals(tab, StringComparison.OrdinalIgnoreCase)
            ? "approval-tab active"
            : "approval-tab";
    }

    protected void SelectRequest(MilestoneWorkflowRequestRow request)
    {
        SelectedRequest = request;
    }

    protected string GetRowSelectorCss(MilestoneWorkflowRequestRow request)
    {
        var selected = DetailsRequest;

        return selected is not null &&
               selected.RequestNo.Equals(request.RequestNo, StringComparison.OrdinalIgnoreCase)
            ? "approval-row-selector selected"
            : "approval-row-selector";
    }

    protected Task OpenSelectedReviewAsync()
    {
        var selected = DetailsRequest;

        if (selected is not null)
            return OpenReviewAsync(selected);

        return Task.CompletedTask;
    }

    protected Task OpenReviewAsync(MilestoneWorkflowRequestRow request)
    {
        if (string.IsNullOrWhiteSpace(request.RequestNo))
            return Task.CompletedTask;

        ActiveReviewRequestNo = request.RequestNo;
        ShowReviewDialog = true;

        return Task.CompletedTask;
    }

    protected Task CloseReviewDialogAsync()
    {
        ShowReviewDialog = false;
        ActiveReviewRequestNo = null;

        return Task.CompletedTask;
    }

    protected async Task HandleDecisionCompletedAsync()
    {
        await LoadAsync();
        await OnDecisionCompleted.InvokeAsync();
    }

    protected static string SafeText(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();
    }

    protected static string GetRequestTypeText(string? requestType)
    {
        return NormalizedRequestType(requestType) switch
        {
            "TaskLink" => "Task Link",
            "TaskRemoval" => "Task Removal",
            "Completion" => "Completion",
            "Reopen" => "Reopen",
            _ => string.IsNullOrWhiteSpace(requestType) ? "Milestone Request" : requestType.Trim()
        };
    }

    protected static string GetRequestedActionText(string? requestType)
    {
        return NormalizedRequestType(requestType) switch
        {
            "TaskLink" => "Link tasks to milestone",
            "TaskRemoval" => "Remove linked task",
            "Completion" => "Complete milestone",
            "Reopen" => "Reopen milestone",
            _ => "Review milestone request"
        };
    }

    protected static string GetRequestTypeBadgeCss(string? requestType)
    {
        return NormalizedRequestType(requestType) switch
        {
            "TaskLink" => "approval-chip purple",
            "TaskRemoval" => "approval-chip danger",
            "Completion" => "approval-chip success",
            "Reopen" => "approval-chip blue",
            _ => "approval-chip muted"
        };
    }

    protected static string GetStatusText(string? status)
    {
        return status switch
        {
            "0" => "Pending Approval",
            "1" => "Approved",
            "2" => "Rejected",
            "3" => "Cancelled",
            _ => string.IsNullOrWhiteSpace(status) ? "Pending" : status.Trim()
        };
    }

    protected static string GetStatusBadgeCss(string? status)
    {
        return status switch
        {
            "1" => "approval-chip success",
            "2" => "approval-chip danger",
            "3" => "approval-chip muted",
            _ => "approval-chip warning"
        };
    }

    protected static double GetAgeHours(MilestoneWorkflowRequestRow row)
    {
        var age = DateTime.Now - row.RequestDate;

        return Math.Max(0, age.TotalHours);
    }

    protected static string GetAgeText(MilestoneWorkflowRequestRow row)
    {
        var age = DateTime.Now - row.RequestDate;

        if (age.TotalDays >= 1)
            return $"{(int)age.TotalDays}d {age.Hours}h";

        if (age.TotalHours >= 1)
            return $"{(int)age.TotalHours}h {age.Minutes}m";

        return $"{Math.Max(0, age.Minutes)}m";
    }

    protected static string GetAgeStatus(MilestoneWorkflowRequestRow row)
    {
        var hours = GetAgeHours(row);

        if (hours >= 48)
            return "Escalated";

        if (hours >= 24)
            return "At Risk";

        return "On Track";
    }

    protected static string GetAgeCss(MilestoneWorkflowRequestRow row)
    {
        var hours = GetAgeHours(row);

        if (hours >= 48)
            return "approval-age-cell danger";

        if (hours >= 24)
            return "approval-age-cell warning";

        return "approval-age-cell success";
    }

    protected static int GetTaskCount(MilestoneWorkflowRequestRow row)
    {
        var property = row.GetType().GetProperty(
            "TaskCount",
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

        if (property is null)
            return 0;

        var value = property.GetValue(row);

        if (value is null)
            return 0;

        if (value is int intValue)
            return Math.Max(0, intValue);

        if (int.TryParse(Convert.ToString(value, CultureInfo.InvariantCulture), out var parsed))
            return Math.Max(0, parsed);

        return 0;
    }

    protected static int GetReadinessPercent(MilestoneWorkflowRequestRow row)
    {
        return NormalizedRequestType(row.RequestType) switch
        {
            "Completion" => 96,
            "TaskLink" => 76,
            "TaskRemoval" => 68,
            "Reopen" => 72,
            _ => 70
        };
    }

    protected static string GetReadinessRingStyle(MilestoneWorkflowRequestRow row)
    {
        return $"--approval-readiness:{GetReadinessPercent(row)}%;";
    }

    protected static int GetReadyTaskCount(MilestoneWorkflowRequestRow row)
    {
        var count = GetTaskCount(row);

        if (count <= 0)
            return 0;

        return Math.Max(0, count - GetInProgressTaskCount(row) - GetBlockedTaskCount(row));
    }

    protected static int GetInProgressTaskCount(MilestoneWorkflowRequestRow row)
    {
        var count = GetTaskCount(row);

        if (count <= 1)
            return 0;

        return NormalizedRequestType(row.RequestType).Equals("TaskLink", StringComparison.OrdinalIgnoreCase)
            ? Math.Max(1, count / 4)
            : 0;
    }

    protected static int GetBlockedTaskCount(MilestoneWorkflowRequestRow row)
    {
        var count = GetTaskCount(row);

        if (count <= 0)
            return 0;

        return NormalizedRequestType(row.RequestType).Equals("Completion", StringComparison.OrdinalIgnoreCase)
            ? 0
            : count >= 5 ? 1 : 0;
    }

    private static string NormalizedRequestType(string? requestType)
    {
        if (string.IsNullOrWhiteSpace(requestType))
            return string.Empty;

        var value = requestType.Trim().Replace(" ", string.Empty, StringComparison.OrdinalIgnoreCase);

        return value switch
        {
            "TaskLink" => "TaskLink",
            "LinkTask" => "TaskLink",
            "LinkTasks" => "TaskLink",
            "TaskRemoval" => "TaskRemoval",
            "TaskRemove" => "TaskRemoval",
            "RemoveTask" => "TaskRemoval",
            "Completion" => "Completion",
            "Complete" => "Completion",
            "MilestoneCompletion" => "Completion",
            "Reopen" => "Reopen",
            "MilestoneReopen" => "Reopen",
            _ => requestType.Trim()
        };
    }

    private static bool Contains(string? source, string value)
    {
        return !string.IsNullOrWhiteSpace(source) &&
               source.Contains(value, StringComparison.OrdinalIgnoreCase);
    }

    private async Task ShowToastAsync(string title, string content, string cssClass)
    {
        if (ToastRef is null)
            return;

        await ToastRef.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass,
            ShowCloseButton = true
        });
    }
    private void ResetFilters()
    {
        SearchText = string.Empty;
        ActiveTab = ApprovalTabs.All;
        RequestTypeFilter = "All";
        ProjectFilter = "All";
        StatusFilter = "All";
        SubmittedDateFilter = null;
        SelectedRequest = null;
    }
    protected static class ApprovalTabs
    {
        public const string All = "All";
        public const string Assigned = "Assigned";
        public const string HighPriority = "HighPriority";
    }
    protected static string GetInitials(string? name)
    {
        if (string.IsNullOrWhiteSpace(name))
            return "?";

        var parts = name.Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
            return parts[0].Substring(0, 1).ToUpperInvariant();

        return string.Concat(
            parts[0].Substring(0, 1),
            parts[^1].Substring(0, 1)).ToUpperInvariant();
    }

    protected sealed record ApprovalFilterOption(string Value, string Text);
}