using MudBlazor;
using Syncfusion.Blazor.Notifications;
using static SmartHouse.Pages.Projectinitialization.Tasks.Dtos.TaskBreakdownDtos;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Pages
{
    public partial class TaskBreakdownApprovals
    {
        private SfToast? _toast;
        private bool _isBusy;
        private bool _showReviewDialog;
        private bool _decisionMode;
        private string _comment = string.Empty;

        private List<TaskBreakdownRequestListItem> _requests = new();
        private List<TaskBreakdownRequestListItem> _filteredRequests = new();

        private TaskBreakdownRequestReview? _review;

        private string _statusFilter = "All Status";
        private string _searchText = string.Empty;
        private DateTime? _rangeStart;
        private DateTime? _rangeEnd;
        private string _requesterFilter = "All Requesters";
        private string _workflowFilter = "All Workflows";

        private readonly List<string> _approvalStatusTabs = new()
    {
        "Pending",
        "Approved",
        "Rejected",
        "All Status"
    };

        private List<string> RequesterFilterOptions
        {
            get
            {
                var options = _requests
                    .Where(x => !string.IsNullOrWhiteSpace(x.RequestedByName))
                    .Select(x => x.RequestedByName.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x)
                    .ToList();

                options.Insert(0, "All Requesters");

                return options;
            }
        }

        private List<string> WorkflowFilterOptions
        {
            get
            {
                var options = _requests
                    .Where(x => !string.IsNullOrWhiteSpace(x.WorkflowCode))
                    .Select(x => x.WorkflowCode.Trim())
                    .Distinct(StringComparer.OrdinalIgnoreCase)
                    .OrderBy(x => x)
                    .ToList();

                options.Insert(0, "All Workflows");

                return options;
            }
        }
        private readonly List<string> _statusOptions = new()
    {
        "All Status",
        "Pending",
        "Approved",
        "Rejected"
    };

        private int TotalRequests => _requests.Count;

        private int PendingRequests =>
            _requests.Count(x => string.Equals(x.Status, "Pending", StringComparison.OrdinalIgnoreCase));

        private int ApprovedRequests =>
            _requests.Count(x => string.Equals(x.Status, "Approved", StringComparison.OrdinalIgnoreCase));

        private int RejectedRequests =>
            _requests.Count(x => string.Equals(x.Status, "Rejected", StringComparison.OrdinalIgnoreCase));

        private int TotalItems =>
            _requests.Sum(x => x.ItemCount);

        private async Task LoadAsync()
        {
            try
            {
                _requests = (await TaskBreakdownService.GetRequestsAsync()).ToList();
                ApplyFilters();
            }
            catch (Exception ex)
            {
                _requests = new List<TaskBreakdownRequestListItem>();
                _filteredRequests = new List<TaskBreakdownRequestListItem>();

                await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
            }
        }

        private void ApplyFilters()
        {
            IEnumerable<TaskBreakdownRequestListItem> query = _requests;

            if (!string.IsNullOrWhiteSpace(_statusFilter) &&
                !string.Equals(_statusFilter, "All Status", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x =>
                    string.Equals(x.Status, _statusFilter, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(_requesterFilter) &&
                !string.Equals(_requesterFilter, "All Requesters", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x =>
                    string.Equals(x.RequestedByName, _requesterFilter, StringComparison.OrdinalIgnoreCase));
            }

            if (!string.IsNullOrWhiteSpace(_workflowFilter) &&
                !string.Equals(_workflowFilter, "All Workflows", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x =>
                    string.Equals(x.WorkflowCode, _workflowFilter, StringComparison.OrdinalIgnoreCase));
            }

            if (_rangeStart.HasValue && _rangeEnd.HasValue)
            {
                var start = _rangeStart.Value.Date;
                var end = _rangeEnd.Value.Date;

                query = query.Where(x =>
                    x.RequestedAtUtc.HasValue &&
                    x.RequestedAtUtc.Value.Date >= start &&
                    x.RequestedAtUtc.Value.Date <= end);
            }

            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                var term = _searchText.Trim();

                query = query.Where(x =>
                    (!string.IsNullOrWhiteSpace(x.RequestNo) &&
                     x.RequestNo.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.ParentTaskId) &&
                     x.ParentTaskId.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.ParentTaskName) &&
                     x.ParentTaskName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.RequestedByName) &&
                     x.RequestedByName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.WorkflowCode) &&
                     x.WorkflowCode.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.Status) &&
                     x.Status.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            _filteredRequests = query.ToList();
        }
        private void ClearFilters()
        {
            _statusFilter = "All Status";
            _requesterFilter = "All Requesters";
            _workflowFilter = "All Workflows";
            _searchText = string.Empty;
            _rangeStart = null;
            _rangeEnd = null;

            ApplyFilters();
        }

        protected override async Task OnInitializedAsync()
        {
            await LoadAsync();
        }

        // private async Task LoadAsync()
        // {
        //     try
        //     {
        //         _requests = (await TaskBreakdownService.GetRequestsAsync()).ToList();
        //     }
        //     catch (Exception ex)
        //     {
        //         await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
        //     }
        // }

        private async Task OpenReviewAsync(TaskBreakdownRequestListItem row, bool decisionMode)
        {
            _review = await TaskBreakdownService.GetRequestReviewAsync(row.RequestNo);
            _decisionMode = decisionMode && row.CanApproveCurrentUser && row.IsPending;
            _comment = string.Empty;
            _showReviewDialog = true;
        }

        private void CloseReview()
        {
            _showReviewDialog = false;
            _review = null;
            _decisionMode = false;
            _comment = string.Empty;
        }

        private async Task ApproveAsync()
        {
            if (_review is null || _isBusy)
                return;

            try
            {
                _isBusy = true;

                await TaskBreakdownService.ApproveAsync(new TaskBreakdownDecisionInput
                {
                    RequestNo = _review.Header.RequestNo,
                    Comment = string.IsNullOrWhiteSpace(_comment) ? "Approved." : _comment.Trim()
                });

                await ShowToastAsync("Approved", "Task breakdown request approved.", "e-toast-success");

                CloseReview();
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Approve Failed", ex.Message, "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private async Task RejectAsync()
        {
            if (_review is null || _isBusy)
                return;

            if (string.IsNullOrWhiteSpace(_comment))
            {
                await ShowToastAsync("Comment Required", "Enter rejection reason.", "e-toast-warning");
                return;
            }

            try
            {
                _isBusy = true;

                await TaskBreakdownService.RejectAsync(new TaskBreakdownDecisionInput
                {
                    RequestNo = _review.Header.RequestNo,
                    Comment = _comment.Trim()
                });

                await ShowToastAsync("Rejected", "Task breakdown request rejected.", "e-toast-success");

                CloseReview();
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Reject Failed", ex.Message, "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private static string DisplayText(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? "-" : value.Trim();
        }
        private void SetStatusFilter(string status)
        {
            _statusFilter = status;
            ApplyFilters();
        }

        private string GetStatusTabCss(string status)
        {
            return string.Equals(_statusFilter, status, StringComparison.OrdinalIgnoreCase)
                ? "visual-status-tab active"
                : "visual-status-tab";
        }

        private static string DisplayStatusFilter(string status)
        {
            return string.Equals(status, "All Status", StringComparison.OrdinalIgnoreCase)
                ? "All"
                : status;
        }
        private async Task ShowToastAsync(string title, string content, string cssClass)
        {
            if (_toast is null)
                return;

            await _toast.ShowAsync(new ToastModel
            {
                Title = title,
                Content = content,
                CssClass = cssClass,
                Icon = cssClass.Contains("success", StringComparison.OrdinalIgnoreCase)
                    ? "e-success toast-icons"
                    : cssClass.Contains("warning", StringComparison.OrdinalIgnoreCase)
                        ? "e-warning toast-icons"
                        : "e-error toast-icons"
            });
        }
    }
}