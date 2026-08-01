using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;
using static SmartHouse.Pages.Projectinitialization.Resources.Dtos.ResourceAllocationLifecycleDtos;

namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation.Views;

public partial class AllocationLifecycleApprovals : ComponentBase, IAsyncDisposable
{
    protected const string TabAll = "all";
    protected const string TabPending = "pending";
    protected const string TabReassign = "reassign";
    protected const string TabDeactivate = "deactivate";
    protected const string TabHandover = "handover";
    protected const string TabClosed = "closed";

    protected const string DetailOverview = "overview";
    protected const string DetailTask = "task";
    protected const string DetailAllocation = "allocation";
    protected const string DetailWorkflow = "workflow";
    protected const string DetailComments = "comments";

    protected const string PrimaryColor = "var(--sh-table-bg-color, var(--env-primary-color, var(--brand-primary-color, #7c3aed)))";

    private const string FilterAll = "all";
    private const string SortNewest = "newest";
    private const string SortOldest = "oldest";
    private const string SortRequest = "request";
    private const string SortTask = "task";
    private const string SortResource = "resource";

    [Inject]
    private IResourceAllocationLifecycleService AllocationLifecycleService { get; set; } = default!;

    [Inject]
    private NavigationManager Navigation { get; set; } = default!;

    [Inject]
    private ILogger<AllocationLifecycleApprovals> Logger { get; set; } = default!;

    [Parameter]
    [SupplyParameterFromQuery(Name = "tab")]
    public string? QueryTab { get; set; }

    protected SfToast? _toast;
    protected SfGrid<AllocationRequestRow>? _requestGrid;

    private CancellationTokenSource? _loadCts;
    private bool _disposed;

    protected bool _hasLoaded;
    protected bool _isLoading;
    protected bool _isBusy;
    protected bool _reviewHistoryLoading;

    protected bool _showFilterDialog;
    protected bool _showReviewDialog;
    protected bool _decisionMode;
    protected bool _compactMode;
    protected string _detailTab = DetailOverview;

    protected string _activeTab = TabPending;
    private string _lastAppliedQueryTab = string.Empty;

    protected string _searchText = string.Empty;
    protected string _sortOption = SortNewest;

    protected string _filterRequestType = FilterAll;
    protected string _filterStatus = FilterAll;
    protected string _filterProject = FilterAll;
    protected string _filterWorkflow = FilterAll;
    protected string _filterPeriod = FilterAll;

    protected string _decisionComment = string.Empty;
    protected string _quickDecisionComment = string.Empty;

    private List<AllocationRequestRow> _allRequests = [];
    protected List<AllocationRequestRow> _pendingRequests = [];
    private List<AllocationRequestRow> _combinedRequests = [];
    protected List<AllocationHistoryRow> _reviewHistory = [];

    protected AllocationRequestRow? _selectedRequest;
    protected AllocationRequestRow? _reviewRequest;

    protected IReadOnlyList<FilterOption> SortOptions { get; } =
    [
        new(SortNewest, "Newest first"),
        new(SortOldest, "Oldest first"),
        new(SortRequest, "Request number"),
        new(SortTask, "Task name"),
        new(SortResource, "Resource name")
    ];

    protected IReadOnlyList<FilterOption> RequestTypeOptions { get; } =
    [
        new(FilterAll, "All request types"),
        new("reassign", "Reassign allocation"),
        new("deactivate", "Deactivate allocation"),
        new("handover", "Handover allocation"),
        new("transfercontinuity", "Transfer continuity"),
        new("offboardingcontinuity", "Offboarding continuity")
    ];

    protected IReadOnlyList<FilterOption> StatusOptions { get; } =
    [
        new(FilterAll, "All statuses"),
        new("pending", "Pending"),
        new("approved", "Approved"),
        new("rejected", "Rejected")
    ];

    protected IReadOnlyList<FilterOption> PeriodOptions { get; } =
    [
        new(FilterAll, "Any time"),
        new("today", "Today"),
        new("7", "Last 7 days"),
        new("30", "Last 30 days"),
        new("90", "Last 90 days")
    ];

    protected IReadOnlyList<FilterOption> ProjectOptions =>
        BuildDynamicOptions(
            _combinedRequests.Select(row => row.ProjectCode),
            "All projects");

    protected IReadOnlyList<FilterOption> WorkflowOptions =>
        BuildDynamicOptions(
            _combinedRequests.Select(row => row.WorkflowCode),
            "All workflows");

    protected List<AllocationRequestRow> VisibleRequests => BuildVisibleRequests();

    protected int AllCount => _combinedRequests.Count;
    protected int PendingCount => _pendingRequests.Count;
    protected int ReassignmentCount => _combinedRequests.Count(row => row.IsReassignment);

    protected int DeactivationCount =>
        _combinedRequests.Count(row => EqualsIgnoreCase(row.RequestType, "Deactivate"));

    protected int HandoverCount =>
        _combinedRequests.Count(row =>
            row.RequiresHandover ||
            EqualsIgnoreCase(row.RequestType, "Handover") ||
            EqualsIgnoreCase(row.RequestType, "TransferContinuity") ||
            EqualsIgnoreCase(row.RequestType, "OffboardingContinuity"));

    protected int ApprovedCount =>
        _combinedRequests.Count(row => EqualsIgnoreCase(row.Status, "Approved"));

    protected int RejectedCount =>
        _combinedRequests.Count(row => EqualsIgnoreCase(row.Status, "Rejected"));

    protected int ClosedCount => ApprovedCount + RejectedCount;

    protected int ActiveAdvancedFilterCount
    {
        get
        {
            var count = 0;

            if (!EqualsIgnoreCase(_filterRequestType, FilterAll)) count++;
            if (!EqualsIgnoreCase(_filterStatus, FilterAll)) count++;
            if (!EqualsIgnoreCase(_filterProject, FilterAll)) count++;
            if (!EqualsIgnoreCase(_filterWorkflow, FilterAll)) count++;
            if (!EqualsIgnoreCase(_filterPeriod, FilterAll)) count++;

            return count;
        }
    }

    protected string CurrentTabTitle => _activeTab switch
    {
        TabAll => "All Allocation Requests",
        TabPending => "Pending My Approval",
        TabReassign => "Reassignment Requests",
        TabDeactivate => "Deactivation Requests",
        TabHandover => "Handover and Continuity",
        TabClosed => "Closed Requests",
        _ => "Allocation Requests"
    };

    protected override void OnParametersSet()
    {
        var normalized = NormalizeTab(QueryTab);

        if (EqualsIgnoreCase(normalized, _lastAppliedQueryTab))
            return;

        _activeTab = normalized;
        _lastAppliedQueryTab = normalized;

        if (_hasLoaded)
            EnsureSelectionIsVisible();
    }

    protected override async Task OnInitializedAsync()
    {
        await LoadDataAsync();
    }

    protected async Task RefreshAsync()
    {
        await LoadDataAsync();
    }

    private async Task LoadDataAsync()
    {
        CancelCurrentLoad();

        _loadCts = new CancellationTokenSource();
        var token = _loadCts.Token;

        try
        {
            _isLoading = true;

            var allTask = LoadAllRequestsSafeAsync(token);
            var pendingTask = LoadPendingRequestsSafeAsync(token);

            await Task.WhenAll(allTask, pendingTask);
            token.ThrowIfCancellationRequested();

            _allRequests = allTask.Result;
            _pendingRequests = pendingTask.Result;
            _combinedRequests = MergeRequests(_allRequests, _pendingRequests);

            EnsureSelectionIsVisible();
            _hasLoaded = true;
        }
        catch (OperationCanceledException) when (token.IsCancellationRequested)
        {
            // A newer refresh or navigation cancelled this load.
        }
        catch (Exception ex)
        {
            Logger.LogError(ex, "Failed to load allocation lifecycle approval command center.");

            await ShowToastAsync(
                "Allocation Approvals",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            if (!token.IsCancellationRequested)
            {
                _isLoading = false;
                await InvokeAsync(StateHasChanged);
            }
        }
    }

    private async Task<List<AllocationRequestRow>> LoadAllRequestsSafeAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return (await AllocationLifecycleService.GetRequestsAsync(cancellationToken)).ToList();
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogInformation(
                ex,
                "Current user cannot load the complete allocation lifecycle request register.");

            return [];
        }
    }

    private async Task<List<AllocationRequestRow>> LoadPendingRequestsSafeAsync(
        CancellationToken cancellationToken)
    {
        try
        {
            return (await AllocationLifecycleService
                    .GetPendingRequestsForCurrentApproverAsync(cancellationToken))
                .ToList();
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogInformation(
                ex,
                "Current user cannot approve allocation lifecycle requests.");

            return [];
        }
    }

    private static List<AllocationRequestRow> MergeRequests(
        IEnumerable<AllocationRequestRow> allRequests,
        IEnumerable<AllocationRequestRow> pendingRequests)
    {
        var result = new Dictionary<string, AllocationRequestRow>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var row in allRequests)
            result[BuildRequestKey(row)] = row;

        foreach (var pending in pendingRequests)
        {
            var key = BuildRequestKey(pending);

            if (result.TryGetValue(key, out var existing))
                MergeMissingFields(pending, existing);

            result[key] = pending;
        }

        return result.Values
            .OrderByDescending(row => row.RequestedAtUtc)
            .ThenByDescending(row => row.RequestNo)
            .ToList();
    }

    private static void MergeMissingFields(
        AllocationRequestRow target,
        AllocationRequestRow source)
    {
        target.TaskName = Prefer(target.TaskName, source.TaskName);
        target.ResourceName = Prefer(target.ResourceName, source.ResourceName);
        target.NewResourceName = Prefer(target.NewResourceName, source.NewResourceName);
        target.WorkflowCode = Prefer(target.WorkflowCode, source.WorkflowCode);
        target.Status = Prefer(target.Status, source.Status);
        target.Reason = Prefer(target.Reason, source.Reason);
        target.Remarks = Prefer(target.Remarks, source.Remarks);
        target.RequestedByName = Prefer(target.RequestedByName, source.RequestedByName);
        target.RequestedByUserId = Prefer(target.RequestedByUserId, source.RequestedByUserId);
        target.RequestedAtUtc ??= source.RequestedAtUtc;
        target.NewResourceId ??= source.NewResourceId;
        target.NewUnit ??= source.NewUnit;
    }

    private List<AllocationRequestRow> BuildVisibleRequests()
    {
        IEnumerable<AllocationRequestRow> query = _activeTab switch
        {
            TabPending => _pendingRequests,
            TabReassign => _combinedRequests.Where(row => row.IsReassignment),
            TabDeactivate => _combinedRequests.Where(row =>
                EqualsIgnoreCase(row.RequestType, "Deactivate")),
            TabHandover => _combinedRequests.Where(row =>
                row.RequiresHandover ||
                EqualsIgnoreCase(row.RequestType, "Handover") ||
                EqualsIgnoreCase(row.RequestType, "TransferContinuity") ||
                EqualsIgnoreCase(row.RequestType, "OffboardingContinuity")),
            TabClosed => _combinedRequests.Where(IsClosed),
            _ => _combinedRequests
        };

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var term = _searchText.Trim();

            query = query.Where(row =>
                Contains(row.RequestNo, term) ||
                Contains(row.RequestType, term) ||
                Contains(row.ProjectCode, term) ||
                Contains(row.TaskId, term) ||
                Contains(row.TaskName, term) ||
                Contains(row.ResourceName, term) ||
                Contains(row.NewResourceName, term) ||
                Contains(row.WorkflowCode, term) ||
                Contains(row.CurrentRoleCode, term) ||
                Contains(row.Status, term) ||
                Contains(row.RequestedByName, term) ||
                Contains(row.Reason, term) ||
                Contains(row.Remarks, term));
        }

        if (!EqualsIgnoreCase(_filterRequestType, FilterAll))
        {
            query = query.Where(row =>
                EqualsIgnoreCase(row.RequestType, _filterRequestType));
        }

        if (!EqualsIgnoreCase(_filterStatus, FilterAll))
        {
            query = query.Where(row =>
                EqualsIgnoreCase(row.Status, _filterStatus));
        }

        if (!EqualsIgnoreCase(_filterProject, FilterAll))
        {
            query = query.Where(row =>
                EqualsIgnoreCase(row.ProjectCode, _filterProject));
        }

        if (!EqualsIgnoreCase(_filterWorkflow, FilterAll))
        {
            query = query.Where(row =>
                EqualsIgnoreCase(row.WorkflowCode, _filterWorkflow));
        }

        query = ApplyPeriodFilter(query, _filterPeriod);

        query = _sortOption switch
        {
            SortOldest => query
                .OrderBy(row => row.RequestedAtUtc)
                .ThenBy(row => row.RequestNo),
            SortRequest => query.OrderBy(row => row.RequestNo),
            SortTask => query
                .OrderBy(row => row.TaskName)
                .ThenByDescending(row => row.RequestedAtUtc),
            SortResource => query
                .OrderBy(row => row.ResourceName)
                .ThenByDescending(row => row.RequestedAtUtc),
            _ => query
                .OrderByDescending(row => row.RequestedAtUtc)
                .ThenByDescending(row => row.RequestNo)
        };

        return query.ToList();
    }

    private static IEnumerable<AllocationRequestRow> ApplyPeriodFilter(
        IEnumerable<AllocationRequestRow> source,
        string period)
    {
        if (EqualsIgnoreCase(period, FilterAll))
            return source;

        var today = DateTime.UtcNow.Date;

        if (EqualsIgnoreCase(period, "today"))
        {
            return source.Where(row =>
                row.RequestedAtUtc.HasValue &&
                row.RequestedAtUtc.Value.Date == today);
        }

        if (!int.TryParse(period, out var days) || days <= 0)
            return source;

        var threshold = DateTime.UtcNow.AddDays(-days);

        return source.Where(row =>
            row.RequestedAtUtc.HasValue &&
            row.RequestedAtUtc.Value >= threshold);
    }

    protected void ChangeTab(string tab)
    {
        _activeTab = NormalizeTab(tab);
        _lastAppliedQueryTab = _activeTab;

        Navigation.NavigateTo(
            $"/resource/allocation-lifecycle-requests?tab={_activeTab}",
            replace: true);

        EnsureSelectionIsVisible();
    }

    protected void SetCompactMode(bool compact)
    {
        _compactMode = compact;
    }

    protected void OnSearchInput(InputEventArgs args)
    {
        _searchText = args.Value?.ToString() ?? string.Empty;
        EnsureSelectionIsVisible();
    }

    protected void OpenFilterDialog()
    {
        _showFilterDialog = true;
    }

    protected void ApplyAdvancedFilters()
    {
        _showFilterDialog = false;
        EnsureSelectionIsVisible();
    }

    protected void ClearAdvancedFilters()
    {
        _filterRequestType = FilterAll;
        _filterStatus = FilterAll;
        _filterProject = FilterAll;
        _filterWorkflow = FilterAll;
        _filterPeriod = FilterAll;
    }

    protected void ClearAllFilters()
    {
        _searchText = string.Empty;
        _sortOption = SortNewest;
        ClearAdvancedFilters();
        EnsureSelectionIsVisible();
    }

    protected void OnRequestRowSelected(RowSelectEventArgs<AllocationRequestRow> args)
    {
        if (args.Data is null)
            return;

        _selectedRequest = args.Data;
        _quickDecisionComment = string.Empty;
        _detailTab = DetailOverview;
    }

    protected void ClearSelectedRequest()
    {
        _selectedRequest = null;
        _quickDecisionComment = string.Empty;
        _detailTab = DetailOverview;
    }

    private void EnsureSelectionIsVisible()
    {
        var visible = BuildVisibleRequests();

        if (_selectedRequest is null)
        {
            _selectedRequest = visible.FirstOrDefault();
            return;
        }

        var stillVisible = visible.Any(row =>
            IsSameRequest(row, _selectedRequest));

        if (!stillVisible)
            _selectedRequest = visible.FirstOrDefault();
    }

    protected async Task OpenReviewAsync(
        AllocationRequestRow row,
        bool decisionMode)
    {
        if (_isBusy)
            return;

        try
        {
            _isBusy = true;
            _reviewHistory = [];
            _reviewHistoryLoading = true;

            var review = await AllocationLifecycleService.GetReviewAsync(
                row.RequestNo,
                row.ResourceId);

            _reviewRequest = review ?? CloneRequest(row);
            MergeReviewContext(_reviewRequest, row);

            _decisionMode = decisionMode && CanActOn(row);
            _decisionComment = string.Empty;
            _showReviewDialog = true;

            await InvokeAsync(StateHasChanged);

            _reviewHistory = await LoadReviewHistorySafeAsync(_reviewRequest);
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Failed to open allocation lifecycle review. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                row.RequestNo,
                row.ResourceId);

            await ShowToastAsync(
                "Review Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _reviewHistoryLoading = false;
            _isBusy = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    private async Task<List<AllocationHistoryRow>> LoadReviewHistorySafeAsync(
        AllocationRequestRow request)
    {
        if (!int.TryParse(request.ProjectCode, out var projectCode) ||
            projectCode <= 0)
        {
            return [];
        }

        int? taskId = int.TryParse(request.TaskId, out var parsedTaskId)
            ? parsedTaskId
            : null;

        try
        {
            return (await AllocationLifecycleService.GetHistoryAsync(
                    projectCode,
                    taskId,
                    request.ResourceId))
                .ToList();
        }
        catch (UnauthorizedAccessException ex)
        {
            Logger.LogInformation(
                ex,
                "Current user cannot view allocation lifecycle history.");

            return [];
        }
    }

    protected void CloseReviewDialog()
    {
        if (_isBusy)
            return;

        ResetReviewState();
    }

    private void ResetReviewState()
    {
        _showReviewDialog = false;
        _reviewRequest = null;
        _reviewHistory = [];
        _decisionMode = false;
        _decisionComment = string.Empty;
        _reviewHistoryLoading = false;
    }

    protected async Task ApproveReviewAsync()
    {
        if (_reviewRequest is null)
            return;

        await ExecuteDecisionAsync(
            _reviewRequest,
            approve: true,
            _decisionComment);
    }

    protected async Task RejectReviewAsync()
    {
        if (_reviewRequest is null)
            return;

        if (string.IsNullOrWhiteSpace(_decisionComment))
        {
            await ShowToastAsync(
                "Rejection Comment Required",
                "Enter a clear reason before rejecting this allocation request.",
                "e-toast-warning");

            return;
        }

        await ExecuteDecisionAsync(
            _reviewRequest,
            approve: false,
            _decisionComment);
    }

    protected async Task QuickApproveAsync(AllocationRequestRow request)
    {
        if (!CanActOn(request))
            return;

        await ExecuteDecisionAsync(
            request,
            approve: true,
            _quickDecisionComment);
    }

    protected async Task QuickRejectAsync(AllocationRequestRow request)
    {
        if (!CanActOn(request))
            return;

        if (string.IsNullOrWhiteSpace(_quickDecisionComment))
        {
            await ShowToastAsync(
                "Rejection Comment Required",
                "Enter a rejection reason in the approval comment box.",
                "e-toast-warning");

            return;
        }

        await ExecuteDecisionAsync(
            request,
            approve: false,
            _quickDecisionComment);
    }

    private async Task ExecuteDecisionAsync(
        AllocationRequestRow request,
        bool approve,
        string? comment)
    {
        if (_isBusy)
            return;

        try
        {
            _isBusy = true;

            var decision = new AllocationLifecycleDecision
            {
                RequestNo = request.RequestNo,
                ResourceId = request.ResourceId,
                Comment = comment?.Trim() ?? string.Empty
            };

            if (approve)
            {
                await AllocationLifecycleService.ApproveAsync(decision);

                await ShowToastAsync(
                    "Allocation Request Approved",
                    "The workflow decision was recorded successfully.",
                    "e-toast-success");
            }
            else
            {
                await AllocationLifecycleService.RejectAsync(decision);

                await ShowToastAsync(
                    "Allocation Request Rejected",
                    "The request was rejected and the allocation pending marker was cleared.",
                    "e-toast-success");
            }

            ResetReviewState();
            _quickDecisionComment = string.Empty;

            await LoadDataAsync();
        }
        catch (Exception ex)
        {
            Logger.LogError(
                ex,
                "Allocation lifecycle decision failed. RequestNo: {RequestNo}, ResourceId: {ResourceId}, Approved: {Approved}",
                request.RequestNo,
                request.ResourceId,
                approve);

            await ShowToastAsync(
                approve ? "Approval Failed" : "Rejection Failed",
                ex.Message,
                "e-toast-danger");
        }
        finally
        {
            _isBusy = false;
            await InvokeAsync(StateHasChanged);
        }
    }

    protected bool CanActOn(AllocationRequestRow? row)
    {
        if (row is null || !row.IsPending)
            return false;

        return _pendingRequests.Any(pending =>
            IsSameRequest(pending, row));
    }

    protected void SetDetailTab(string tab)
    {
        _detailTab = tab switch
        {
            DetailTask => DetailTask,
            DetailAllocation => DetailAllocation,
            DetailWorkflow => DetailWorkflow,
            DetailComments => DetailComments,
            _ => DetailOverview
        };
    }

    protected string GetDetailTabCss(string tab) =>
        EqualsIgnoreCase(_detailTab, tab)
            ? "alc-detail-tab active"
            : "alc-detail-tab";

    protected string GetKpiProgressStyle(int count)
    {
        if (AllCount <= 0)
            return "width: 0%;";

        var percentage = Math.Clamp((count * 100m) / AllCount, 6m, 100m);
        return $"width: {percentage:0.##}%;";
    }

    protected string GetQueueCardCss(AllocationRequestRow row) =>
        _selectedRequest is not null && IsSameRequest(row, _selectedRequest)
            ? "alc-queue-card selected"
            : "alc-queue-card";

    protected static string GetRiskBadgeCss(AllocationRequestRow row) =>
        $"alc-risk-badge {GetRiskLevel(row).ToLowerInvariant()}";

    protected static string GetRiskTextCss(AllocationRequestRow row) =>
        $"alc-risk-text {GetRiskLevel(row).ToLowerInvariant()}";

    protected static int GetRiskScore(AllocationRequestRow row)
    {
        var score = 12;

        if (row.RequiresHandover)
            score += 24;

        if (row.TaskProgressAtRequest >= 50)
            score += 18;

        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            score += row.TaskProgressAtRequest > 0 ? 32 : 12;

        return Math.Clamp(score, 0, 100);
    }

    protected static string GetRelativeDate(DateTime? value)
    {
        if (!value.HasValue)
            return "—";

        var local = value.Value.ToLocalTime();
        var difference = DateTime.Now - local;

        if (difference.TotalMinutes < 1)
            return "Just now";

        if (difference.TotalMinutes < 60)
            return $"{Math.Max(1, (int)difference.TotalMinutes)} min ago";

        if (difference.TotalHours < 24)
            return $"Today, {local:HH:mm}";

        if (difference.TotalDays < 2)
            return $"Yesterday, {local:HH:mm}";

        return local.ToString("dd MMM yyyy");
    }

    protected static string GetSummaryTargetCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-summary-resource target deactivate"
            : "alc-summary-resource target";

    protected static string GetLargeAllocationArrowCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-large-allocation-arrow deactivate"
            : "alc-large-allocation-arrow";

    protected static string GetLargeTargetCardCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-large-resource-card target deactivate"
            : "alc-large-resource-card target";

    protected string GetKpiCardCss(string tab) =>
        EqualsIgnoreCase(_activeTab, tab)
            ? "alc-kpi-card active"
            : "alc-kpi-card";

    protected string GetTabButtonCss(string tab) =>
        EqualsIgnoreCase(_activeTab, tab)
            ? "alc-tab-button active"
            : "alc-tab-button";

    protected string GetViewModeButtonCss(bool compact) =>
        _compactMode == compact
            ? "alc-view-button active"
            : "alc-view-button";

    protected string GetGridHostCss() =>
        _compactMode
            ? "alc-grid-host compact"
            : "alc-grid-host";

    protected static string GetRequestIcon(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return Icons.Material.Filled.PersonRemove;

        if (row.RequiresHandover ||
            EqualsIgnoreCase(row.RequestType, "Handover") ||
            EqualsIgnoreCase(row.RequestType, "TransferContinuity") ||
            EqualsIgnoreCase(row.RequestType, "OffboardingContinuity"))
        {
            return Icons.Material.Filled.Groups;
        }

        if (row.IsReassignment)
            return Icons.Material.Filled.SwapHoriz;

        return Icons.Material.Filled.Assignment;
    }

    protected static string GetRequestIconCss(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return "alc-request-type-icon deactivate";

        if (row.RequiresHandover ||
            EqualsIgnoreCase(row.RequestType, "Handover") ||
            EqualsIgnoreCase(row.RequestType, "TransferContinuity") ||
            EqualsIgnoreCase(row.RequestType, "OffboardingContinuity"))
        {
            return "alc-request-type-icon handover";
        }

        if (row.IsReassignment)
            return "alc-request-type-icon reassign";

        return "alc-request-type-icon neutral";
    }

    protected static string GetRequestTypeLabel(AllocationRequestRow row)
    {
        return row.RequestType?.Trim().ToLowerInvariant() switch
        {
            "deactivate" => "Deactivate Allocation",
            "reassign" => "Reassign Allocation",
            "handover" => "Handover Allocation",
            "transfercontinuity" => "Transfer Continuity",
            "offboardingcontinuity" => "Offboarding Continuity",
            _ => string.IsNullOrWhiteSpace(row.RequestType)
                ? "Allocation Lifecycle Request"
                : row.RequestType.Trim()
        };
    }

    protected static string GetStatusCss(string? status)
    {
        return status?.Trim().ToLowerInvariant() switch
        {
            "pending" => "alc-status-chip pending",
            "approved" => "alc-status-chip approved",
            "rejected" => "alc-status-chip rejected",
            _ => "alc-status-chip neutral"
        };
    }

    protected static string GetMovementArrowCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-change-arrow deactivate"
            : "alc-change-arrow";

    protected static string GetMovementIcon(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? Icons.Material.Filled.Close
            : Icons.Material.Filled.ArrowForward;

    protected static string GetTargetResourceCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-resource-person target deactivate"
            : "alc-resource-person target";

    protected static string GetTargetResourceIcon(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? Icons.Material.Filled.PersonOff
            : Icons.Material.Filled.Person;

    protected static string GetTargetResourceCaption(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "After Approval"
            : "New Resource";

    protected static string GetTargetResourceName(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "Allocation Deactivated"
            : DisplayText(row.NewResourceName);

    protected static string GetTargetResourceMeta(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return "No active assignment";

        var resourceId = row.NewResourceId.HasValue
            ? row.NewResourceId.Value.ToString()
            : "—";

        return $"ID {resourceId} • {FormatNullableUnit(row.NewUnit)}";
    }

    protected static string GetDetailsArrowCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-details-arrow deactivate"
            : "alc-details-arrow";

    protected static string GetDetailsTargetCardCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-details-resource-card target deactivate"
            : "alc-details-resource-card target";

    protected static string GetContinuityLabel(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return "Responsibility closes after approval";

        return string.IsNullOrWhiteSpace(row.ContinuityMode)
            ? "Continuity: Normal"
            : $"Continuity: {row.ContinuityMode.Trim()}";
    }

    protected static string GetWorkflowTimelineCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.Status, "Rejected")
            ? "alc-workflow-timeline rejected"
            : "alc-workflow-timeline";

    protected static string GetCurrentApprovalStepCss(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.Status, "Pending")) return "active";
        if (IsClosed(row)) return "completed";
        return string.Empty;
    }

    protected static string GetCompletionStepCss(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.Status, "Approved")) return "completed";
        if (EqualsIgnoreCase(row.Status, "Rejected")) return "rejected";
        return string.Empty;
    }

    protected static string GetClosedStatusIcon(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.Status, "Approved")
            ? Icons.Material.Filled.Check
            : Icons.Material.Filled.Close;

    protected static string GetCompletionLabel(AllocationRequestRow row) =>
        row.Status?.Trim().ToLowerInvariant() switch
        {
            "approved" => "Approved",
            "rejected" => "Rejected",
            _ => "Completed"
        };

    protected static string GetCompletionCaption(AllocationRequestRow row) =>
        row.Status?.Trim().ToLowerInvariant() switch
        {
            "approved" => "Final action applied",
            "rejected" => "Request closed",
            _ => "Awaiting final decision"
        };

    protected static string GetReviewConnectorCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-review-connector deactivate"
            : "alc-review-connector";

    protected static string GetReviewTargetNodeCss(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "alc-review-resource-node target deactivate"
            : "alc-review-resource-node target";

    protected static string GetImpactConnectorText(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return "Close allocation";

        return row.RequiresHandover
            ? "Handover responsibility"
            : "Reassign responsibility";
    }

    protected static string GetTargetResourceIdentity(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
            return "No replacement resource";

        return row.NewResourceId.HasValue
            ? $"Resource ID {row.NewResourceId.Value}"
            : "Resource ID —";
    }

    protected static string GetTargetUnitText(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "Unit: 0%"
            : FormatNullableUnit(row.NewUnit);

    protected static string GetTargetAllocationStatus(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "Deactivated"
            : "Active after approval";

    protected static string GetRiskIndicatorCss(AllocationRequestRow row) =>
        GetRiskLevel(row) switch
        {
            "High" => "alc-risk-indicator high",
            "Medium" => "alc-risk-indicator medium",
            _ => "alc-risk-indicator low"
        };

    protected static string GetRiskLevel(AllocationRequestRow row)
    {
        if (EqualsIgnoreCase(row.RequestType, "Deactivate") &&
            row.TaskProgressAtRequest > 0)
        {
            return "High";
        }

        if (row.RequiresHandover || row.TaskProgressAtRequest >= 50)
            return "Medium";

        return "Low";
    }

    protected static string GetContinuityAssessment(AllocationRequestRow row)
    {
        if (row.RequiresHandover)
            return "Managed handover required";

        if (EqualsIgnoreCase(row.RequestType, "Deactivate"))
        {
            return row.TaskProgressAtRequest > 0
                ? "Potential task interruption"
                : "No started work detected";
        }

        return "Replacement continuity available";
    }

    protected static string GetAssignmentOutcome(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.RequestType, "Deactivate")
            ? "Current allocation will close"
            : "Responsibility moves to replacement";

    protected static string GetPercentageText(int count) =>
        count == 1
            ? "1 allocation request"
            : $"{count} allocation requests";

    protected string GetPendingTrendText() =>
        PendingCount == 0
            ? "Approval queue is clear"
            : $"{PendingCount} request(s) require action";

    protected static string DisplayText(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "—"
            : value.Trim();

    protected static string FormatDate(DateTime? value) =>
        value.HasValue
            ? value.Value.ToLocalTime().ToString("dd MMM yyyy, HH:mm")
            : "—";

    protected static string FormatUnit(decimal value) => $"{value:0.##}% unit";

    protected static string FormatNullableUnit(decimal? value) =>
        value.HasValue
            ? $"{value.Value:0.##}% unit"
            : "Unit —";

    protected static string FormatPercent(decimal value) =>
        $"{Math.Clamp(value, 0, 100):0.##}%";

    protected static string FormatDecimal(decimal value) => $"{value:0.##}";

    protected static double ToDouble(decimal value) =>
        Convert.ToDouble(Math.Clamp(value, 0, 100));

    protected static bool IsClosed(AllocationRequestRow row) =>
        EqualsIgnoreCase(row.Status, "Approved") ||
        EqualsIgnoreCase(row.Status, "Rejected");

    private static IReadOnlyList<FilterOption> BuildDynamicOptions(
        IEnumerable<string> values,
        string allLabel)
    {
        var options = new List<FilterOption>
        {
            new(FilterAll, allLabel)
        };

        options.AddRange(
            values
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Select(value => value.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value)
                .Select(value => new FilterOption(value, value)));

        return options;
    }

    private static AllocationRequestRow CloneRequest(AllocationRequestRow source)
    {
        return new AllocationRequestRow
        {
            RequestNo = source.RequestNo,
            RequestType = source.RequestType,
            ProjectCode = source.ProjectCode,
            TaskId = source.TaskId,
            TaskName = source.TaskName,
            ResourceId = source.ResourceId,
            ResourceName = source.ResourceName,
            CurrentUnit = source.CurrentUnit,
            NewResourceId = source.NewResourceId,
            NewResourceName = source.NewResourceName,
            NewUnit = source.NewUnit,
            OldAllocationStatus = source.OldAllocationStatus,
            TaskStatusAtRequest = source.TaskStatusAtRequest,
            TaskProgressAtRequest = source.TaskProgressAtRequest,
            TaskWorkAtRequest = source.TaskWorkAtRequest,
            ContinuityMode = source.ContinuityMode,
            RequiresHandover = source.RequiresHandover,
            WorkflowCode = source.WorkflowCode,
            CurrentRoleCode = source.CurrentRoleCode,
            Status = source.Status,
            Reason = source.Reason,
            Remarks = source.Remarks,
            RequestedByUserId = source.RequestedByUserId,
            RequestedByName = source.RequestedByName,
            RequestedAtUtc = source.RequestedAtUtc
        };
    }

    private static void MergeReviewContext(
        AllocationRequestRow target,
        AllocationRequestRow source)
    {
        target.CurrentRoleCode = Prefer(target.CurrentRoleCode, source.CurrentRoleCode);
        target.Status = Prefer(target.Status, source.Status);
        target.WorkflowCode = Prefer(target.WorkflowCode, source.WorkflowCode);
        target.RequestedByName = Prefer(target.RequestedByName, source.RequestedByName);
        target.RequestedAtUtc ??= source.RequestedAtUtc;
    }

    private static string NormalizeTab(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            TabAll => TabAll,
            TabPending => TabPending,
            TabReassign => TabReassign,
            TabDeactivate => TabDeactivate,
            TabHandover => TabHandover,
            TabClosed => TabClosed,
            _ => TabPending
        };

    private static bool Contains(string? value, string term) =>
        !string.IsNullOrWhiteSpace(value) &&
        value.Contains(term, StringComparison.OrdinalIgnoreCase);

    private static bool EqualsIgnoreCase(string? left, string? right) =>
        string.Equals(
            left?.Trim(),
            right?.Trim(),
            StringComparison.OrdinalIgnoreCase);

    private static bool IsSameRequest(
        AllocationRequestRow left,
        AllocationRequestRow right) =>
        EqualsIgnoreCase(left.RequestNo, right.RequestNo) &&
        left.ResourceId == right.ResourceId;

    private static string BuildRequestKey(AllocationRequestRow row) =>
        $"{row.RequestNo.Trim()}::{row.ResourceId}";

    private static string Prefer(string? preferred, string? fallback) =>
        !string.IsNullOrWhiteSpace(preferred)
            ? preferred.Trim()
            : fallback?.Trim() ?? string.Empty;

    private async Task ShowToastAsync(
        string title,
        string content,
        string cssClass)
    {
        if (_toast is null || _disposed)
            return;

        await _toast.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass,
            ShowCloseButton = true
        });
    }

    private void CancelCurrentLoad()
    {
        if (_loadCts is null)
            return;

        try
        {
            _loadCts.Cancel();
        }
        catch
        {
            // Ignore cancellation races during navigation/disposal.
        }

        _loadCts.Dispose();
        _loadCts = null;
    }

    public ValueTask DisposeAsync()
    {
        _disposed = true;
        CancelCurrentLoad();
        return ValueTask.CompletedTask;
    }

    protected sealed record FilterOption(string Value, string Text);
}
