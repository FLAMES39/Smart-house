using MudBlazor;
using Syncfusion.Blazor.Notifications;
using static SmartHouse.Pages.Projectinitialization.Tasks.Dtos.TaskBreakdownDtos;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Pages
{
    public partial class MyTasks
    {
        private SfToast? _toast;
        private bool _isBusy;
        private bool _showBreakdownDialog;
        private bool _showViewDialog;

        private List<MyAssignedTaskItem> _tasks = new();
        private List<MyAssignedTaskItem> _filteredTasks = new();

        private MyAssignedTaskItem? _selectedTask;

        private string _breakdownReason = string.Empty;
        private string _breakdownRemarks = string.Empty;

        private string _statusFilter = "All Status";
        private string _searchText = string.Empty;
        private DateTime? _rangeStart;
        private DateTime? _rangeEnd;
        private string _priorityFilter = "All Priorities";

        private readonly List<string> _taskStatusTabs = new()
    {
        "All Status",
        "Not Started",
        "In Progress",
        "Completed",
        "Overdue"
    };

        private readonly List<string> _priorityFilterOptions = new()
    {
        "All Priorities",
        "Low",
        "Medium",
        "High",
        "Critical"
    };

        private int OverdueTasks =>
            _tasks.Count(x =>
                x.BaselineEndDate.HasValue &&
                x.BaselineEndDate.Value.Date < DateTime.Today &&
                !string.Equals(x.Status, "Completed", StringComparison.OrdinalIgnoreCase));
        private readonly List<string> _statusOptions = new()
{
    "All Status",
    "Not Started",
    "In Progress",
    "Completed"
};

        private readonly List<string> _priorities = new()
{
    "Low",
    "Medium",
    "High",
    "Critical"
};

        private List<TaskBreakdownRequestItemInput> _breakdownItems = new();

        private int TotalTasks => _tasks.Count;

        private int InProgressTasks =>
            _tasks.Count(x => string.Equals(x.Status, "In Progress", StringComparison.OrdinalIgnoreCase));

        private int NotStartedTasks =>
            _tasks.Count(x => string.Equals(x.Status, "Not Started", StringComparison.OrdinalIgnoreCase));

        private int CompletedTasks =>
            _tasks.Count(x => string.Equals(x.Status, "Completed", StringComparison.OrdinalIgnoreCase));

        private decimal AverageProgress =>
            _tasks.Count == 0 ? 0 : Math.Round(_tasks.Average(x => x.Progress), 1);


        protected override async Task OnInitializedAsync()
        {
            await LoadAsync();
        }

        private async Task LoadAsync()
        {
            try
            {
                _tasks = (await TaskBreakdownService.GetMyAssignedTasksAsync()).ToList();
                ApplyFilters();
            }
            catch (Exception ex)
            {
                _tasks = new List<MyAssignedTaskItem>();
                _filteredTasks = new List<MyAssignedTaskItem>();

                await ShowToastAsync("Load Failed", ex.Message, "e-toast-danger");
            }
        }

        private void ApplyFilters()
        {
            IEnumerable<MyAssignedTaskItem> query = _tasks;

            if (!string.IsNullOrWhiteSpace(_statusFilter) &&
                !string.Equals(_statusFilter, "All Status", StringComparison.OrdinalIgnoreCase))
            {
                if (string.Equals(_statusFilter, "Overdue", StringComparison.OrdinalIgnoreCase))
                {
                    query = query.Where(x =>
                        x.BaselineEndDate.HasValue &&
                        x.BaselineEndDate.Value.Date < DateTime.Today &&
                        !string.Equals(x.Status, "Completed", StringComparison.OrdinalIgnoreCase));
                }
                else
                {
                    query = query.Where(x =>
                        string.Equals(x.Status, _statusFilter, StringComparison.OrdinalIgnoreCase));
                }
            }

            if (!string.IsNullOrWhiteSpace(_priorityFilter) &&
                !string.Equals(_priorityFilter, "All Priorities", StringComparison.OrdinalIgnoreCase))
            {
                query = query.Where(x =>
                    string.Equals(x.Priority, _priorityFilter, StringComparison.OrdinalIgnoreCase));
            }

            if (_rangeStart.HasValue && _rangeEnd.HasValue)
            {
                var start = _rangeStart.Value.Date;
                var end = _rangeEnd.Value.Date;

                query = query.Where(x =>
                    x.BaselineStartDate.HasValue &&
                    x.BaselineEndDate.HasValue &&
                    x.BaselineStartDate.Value.Date <= end &&
                    x.BaselineEndDate.Value.Date >= start);
            }

            if (!string.IsNullOrWhiteSpace(_searchText))
            {
                var term = _searchText.Trim();

                query = query.Where(x =>
                    (!string.IsNullOrWhiteSpace(x.TaskId) &&
                     x.TaskId.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.TaskName) &&
                     x.TaskName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.ParentTaskName) &&
                     x.ParentTaskName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.Status) &&
                     x.Status.Contains(term, StringComparison.OrdinalIgnoreCase)) ||

                    (!string.IsNullOrWhiteSpace(x.Priority) &&
                     x.Priority.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            _filteredTasks = query.ToList();
        }
        private void ClearFilters()
        {
            _statusFilter = "All Status";
            _priorityFilter = "All Priorities";
            _searchText = string.Empty;
            _rangeStart = null;
            _rangeEnd = null;

            ApplyFilters();
        }

        //private void OpenView(MyAssignedTaskItem task)
        //{
        //    _selectedTask = task;
        //    _showViewDialog = true;
        //}

        //private void OpenBreakdownDialog(MyAssignedTaskItem task)
        //{
        //    _selectedTask = task;
        //    _breakdownReason = string.Empty;
        //    _breakdownRemarks = string.Empty;
        //    _breakdownItems = new List<TaskBreakdownRequestItemInput>
        //{
        //    new()
        //    {
        //        Priority = "Medium",
        //        BaselineStartDate = task.BaselineStartDate,
        //        BaselineEndDate = task.BaselineEndDate,
        //        TaskType = "Non-Fixed"
        //    }
        //};

        //    _showBreakdownDialog = true;
        //}

        //private void CloseBreakdownDialog()
        //{
        //    _showBreakdownDialog = false;
        //    _selectedTask = null;
        //    _breakdownItems.Clear();
        //}

        //private void AddBreakdownLine()
        //{
        //    _breakdownItems.Add(new TaskBreakdownRequestItemInput
        //    {
        //        Priority = "Medium",
        //        BaselineStartDate = _selectedTask?.BaselineStartDate,
        //        BaselineEndDate = _selectedTask?.BaselineEndDate,
        //        TaskType = "Non-Fixed"
        //    });
        //}

        //private void RemoveBreakdownLine(TaskBreakdownRequestItemInput item)
        //{
        //    _breakdownItems.Remove(item);
        //}

        //private async Task SubmitBreakdownAsync()
        //{
        //    if (_selectedTask is null || _isBusy)
        //        return;

        //    try
        //    {
        //        _isBusy = true;

        //        var requestNo = await TaskBreakdownService.SubmitBreakdownRequestAsync(
        //            new SubmitTaskBreakdownRequestInput
        //            {
        //                ParentTaskId = _selectedTask.TaskId,
        //                Reason = _breakdownReason,
        //                Remarks = _breakdownRemarks,
        //                Items = _breakdownItems
        //            });

        //        await ShowToastAsync("Submitted", $"Task breakdown request {requestNo} submitted.", "e-toast-success");

        //        CloseBreakdownDialog();
        //        await LoadAsync();
        //    }
        //    catch (Exception ex)
        //    {
        //        await ShowToastAsync("Submit Failed", ex.Message, "e-toast-danger");
        //    }
        //    finally
        //    {
        //        _isBusy = false;
        //    }
        //}

        private static string GetStatusClass(string status)
        {
            return status?.Trim().ToLowerInvariant() switch
            {
                "completed" => "status-chip completed",
                "in progress" => "status-chip progress",
                "not started" => "status-chip notstarted",
                _ => "status-chip"
            };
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
        private int BreakdownItemCount => _breakdownItems.Count;

        private decimal BreakdownTotalCost =>
            _breakdownItems.Sum(x => x.BaselineCost);

        private int BreakdownValidationIssues =>
            _breakdownItems.Count(x => !IsBreakdownItemValid(x));

        private DateTime? BreakdownStartDate =>
            _breakdownItems
                .Where(x => x.BaselineStartDate.HasValue)
                .Select(x => x.BaselineStartDate)
                .Min();

        private DateTime? BreakdownEndDate =>
            _breakdownItems
                .Where(x => x.BaselineEndDate.HasValue)
                .Select(x => x.BaselineEndDate)
                .Max();

        private string BreakdownTotalDurationText
        {
            get
            {
                if (!BreakdownStartDate.HasValue || !BreakdownEndDate.HasValue)
                    return "-";

                var days = (BreakdownEndDate.Value.Date - BreakdownStartDate.Value.Date).Days + 1;

                return days <= 0
                    ? "-"
                    : $"{days}d";
            }
        }

        private void OpenView(MyAssignedTaskItem task)
        {
            _selectedTask = task;
            _showViewDialog = true;
        }

        private void CloseViewDialog()
        {
            _showViewDialog = false;
            _selectedTask = null;
        }

        private void RequestBreakdownFromView()
        {
            if (_selectedTask is null)
                return;

            var task = _selectedTask;

            _showViewDialog = false;
            OpenBreakdownDialog(task);
        }

        private void OpenBreakdownDialog(MyAssignedTaskItem task)
        {
            _selectedTask = task;
            _breakdownReason = string.Empty;
            _breakdownRemarks = string.Empty;

            _breakdownItems = new List<TaskBreakdownRequestItemInput>
    {
        new()
        {
            TaskName = string.Empty,
            Priority = string.IsNullOrWhiteSpace(task.Priority) ? "Medium" : task.Priority,
            BaselineStartDate = task.BaselineStartDate,
            BaselineEndDate = task.BaselineEndDate,
            BaselineCost = 0,
            Notes = string.Empty,
            TaskType = "Non-Fixed"
        }
    };

            _showBreakdownDialog = true;
        }

        private void CloseBreakdownDialog()
        {
            _showBreakdownDialog = false;
            _selectedTask = null;
            _breakdownReason = string.Empty;
            _breakdownRemarks = string.Empty;
            _breakdownItems.Clear();
        }

        private void AddBreakdownLine()
        {
            DateTime? startDate = _selectedTask?.BaselineStartDate;
            DateTime? endDate = _selectedTask?.BaselineEndDate;

            var lastItem = _breakdownItems.LastOrDefault();

            if (lastItem?.BaselineEndDate is not null)
            {
                startDate = lastItem.BaselineEndDate.Value.Date.AddDays(1);
                endDate = _selectedTask?.BaselineEndDate;

                if (endDate.HasValue && startDate.HasValue && endDate.Value.Date < startDate.Value.Date)
                    endDate = startDate;
            }

            _breakdownItems.Add(new TaskBreakdownRequestItemInput
            {
                TaskName = string.Empty,
                Priority = "Medium",
                BaselineStartDate = startDate,
                BaselineEndDate = endDate,
                BaselineCost = 0,
                Notes = string.Empty,
                TaskType = "Non-Fixed"
            });
        }

        private void DuplicateBreakdownLine(TaskBreakdownRequestItemInput item)
        {
            _breakdownItems.Add(new TaskBreakdownRequestItemInput
            {
                TaskName = $"{item.TaskName} Copy".Trim(),
                Priority = string.IsNullOrWhiteSpace(item.Priority) ? "Medium" : item.Priority,
                BaselineStartDate = item.BaselineStartDate,
                BaselineEndDate = item.BaselineEndDate,
                BaselineCost = item.BaselineCost,
                Notes = item.Notes,
                TaskType = string.IsNullOrWhiteSpace(item.TaskType) ? "Non-Fixed" : item.TaskType
            });
        }

        private void RemoveBreakdownLine(TaskBreakdownRequestItemInput item)
        {
            if (_breakdownItems.Count <= 1)
                return;

            _breakdownItems.Remove(item);
        }

        private async Task SubmitBreakdownAsync()
        {
            if (_selectedTask is null || _isBusy)
                return;

            if (string.IsNullOrWhiteSpace(_breakdownReason))
            {
                await ShowToastAsync(
                    "Validation",
                    "Please enter the reason for this task breakdown.",
                    "e-toast-warning");

                return;
            }

            if (_breakdownItems.Count == 0)
            {
                await ShowToastAsync(
                    "Validation",
                    "Add at least one proposed subtask.",
                    "e-toast-warning");

                return;
            }

            if (_breakdownItems.Any(x => !IsBreakdownItemValid(x)))
            {
                await ShowToastAsync(
                    "Validation",
                    "Please complete all required fields for every proposed subtask.",
                    "e-toast-warning");

                return;
            }

            try
            {
                _isBusy = true;

                var requestNo = await TaskBreakdownService.SubmitBreakdownRequestAsync(
                    new SubmitTaskBreakdownRequestInput
                    {
                        ParentTaskId = _selectedTask.TaskId,
                        Reason = _breakdownReason.Trim(),
                        Remarks = string.IsNullOrWhiteSpace(_breakdownRemarks)
                            ? null
                            : _breakdownRemarks.Trim(),
                        Items = _breakdownItems
                    });

                await ShowToastAsync(
                    "Submitted",
                    $"Task breakdown request {requestNo} submitted.",
                    "e-toast-success");

                CloseBreakdownDialog();
                await LoadAsync();
            }
            catch (Exception ex)
            {
                await ShowToastAsync("Submit Failed", ex.Message, "e-toast-danger");
            }
            finally
            {
                _isBusy = false;
            }
        }

        private static bool IsBreakdownItemValid(TaskBreakdownRequestItemInput item)
        {
            if (string.IsNullOrWhiteSpace(item.TaskName))
                return false;

            if (!item.BaselineStartDate.HasValue || !item.BaselineEndDate.HasValue)
                return false;

            if (item.BaselineEndDate.Value.Date < item.BaselineStartDate.Value.Date)
                return false;

            if (item.BaselineCost < 0)
                return false;

            if (string.IsNullOrWhiteSpace(item.Priority))
                return false;

            return true;
        }

        private static string GetItemStateText(TaskBreakdownRequestItemInput item)
        {
            return IsBreakdownItemValid(item) ? "Valid" : "Draft";
        }

        private static string GetItemStateClass(TaskBreakdownRequestItemInput item)
        {
            return IsBreakdownItemValid(item)
                ? "subtask-state-chip valid"
                : "subtask-state-chip draft";
        }

        private static string GetLineDurationText(TaskBreakdownRequestItemInput item)
        {
            if (!item.BaselineStartDate.HasValue || !item.BaselineEndDate.HasValue)
                return "-";

            var days = (item.BaselineEndDate.Value.Date - item.BaselineStartDate.Value.Date).Days + 1;

            return days <= 0
                ? "-"
                : $"{days}d";
        }

        private static string FormatDate(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToString("MMM dd, yyyy")
                : "-";
        }

        private static string FormatDateRange(DateTime? startDate, DateTime? endDate)
        {
            if (!startDate.HasValue && !endDate.HasValue)
                return "-";

            if (startDate.HasValue && !endDate.HasValue)
                return $"{startDate.Value:MMM dd, yyyy} -";

            if (!startDate.HasValue && endDate.HasValue)
                return $"- {endDate.Value:MMM dd, yyyy}";

            return $"{startDate!.Value:MMM dd, yyyy} - {endDate!.Value:MMM dd, yyyy}";
        }

        private static string FormatDuration(decimal duration)
        {
            if (duration <= 0)
                return "-";

            return duration == 1
                ? "1 Day"
                : $"{duration:0.#} Days";
        }

        private static string FormatMoney(decimal value)
        {
            return value <= 0
                ? "0.00"
                : value.ToString("#,##0.00");
        }

        private static string FormatPercent(decimal value)
        {
            return $"{Math.Round(value, 1):0.#}%";
        }

        private static decimal ClampPercent(decimal value)
        {
            if (value < 0)
                return 0;

            if (value > 100)
                return 100;

            return value;
        }

        private static string DisplayText(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? "-"
                : value.Trim();
        }

        private static string GetRemainingDaysText(MyAssignedTaskItem task)
        {
            if (!task.BaselineEndDate.HasValue)
                return "-";

            if (string.Equals(task.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                return "Completed";

            var days = (task.BaselineEndDate.Value.Date - DateTime.Today).Days;

            if (days < 0)
                return $"{Math.Abs(days)} day(s) overdue";

            if (days == 0)
                return "Due today";

            return $"{days} day(s)";
        }
        private void OnSearchInput(Microsoft.AspNetCore.Components.ChangeEventArgs args)
        {
            _searchText = args.Value?.ToString() ?? string.Empty;
            ApplyFilters();
        }
        private void OnDateRangeChanged(Syncfusion.Blazor.Calendars.RangePickerEventArgs<DateTime?> args)
        {
            _rangeStart = args.StartDate;
            _rangeEnd = args.EndDate;

            ApplyFilters();
        }
        private void OnPriorityFilterChanged(Syncfusion.Blazor.DropDowns.ChangeEventArgs<string, string> args)
        {
            _priorityFilter = string.IsNullOrWhiteSpace(args.Value)
                ? "All Priorities"
                : args.Value;

            ApplyFilters();
        }

        private static string GetPriorityClass(string? priority)
        {
            return priority?.Trim().ToLowerInvariant() switch
            {
                "critical" => "priority-chip critical",
                "high" => "priority-chip high",
                "medium" => "priority-chip medium",
                "low" => "priority-chip low",
                _ => "priority-chip"
            };
        }

    }
}