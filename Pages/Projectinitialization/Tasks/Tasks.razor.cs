using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using SmartHouse.Pages.Projectinitialization.Tasks.Dtos;
using SmartHouse.Pages.Shared.Models;
using Syncfusion.Blazor.Calendars;
using Syncfusion.Blazor.Data;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Notifications;
using Syncfusion.Blazor.TreeGrid;
using System.Globalization;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public partial class Tasks
    {
        private SfToast? ToastObj;
        private SfTreeGrid<TaskModel>? TasksTreeGrid;
        private bool _renderTaskNotesEditor;
        private int _taskNotesEditorRenderKey;
        private string ToastPosition = "Right";
        private bool isDialogVisible = false;
        private bool isDeleteDialogVisible = false;

        private TaskModel selectedTask = new();
        private TaskModel? taskPendingDelete;

        private List<TaskModel> allTasks = new();
        private List<TaskModel> taskmodel = new();

        private List<string> taskpriority = new() { "Low", "Medium", "High", "Critical" };
        private List<string> taskstatus = new() { "Not Started", "In Progress", "Completed" };
        private List<string> taskStatusOptions = new() { "In Progress", "Not Started", "Completed", "All Tasks" };
        private List<TaskIDModel> taskidmodel = new();
        private bool _showTaskDialog;
        private Query childQuery = new Query().Where("ParentId", "equal", null);
        private string selectedTaskStatusDisplay = "In Progress";
        private string? selectedTaskStatus = "In Progress";
        private string searchText = string.Empty;
        private DateTime? dateRangeStart;
        private DateTime? dateRangeEnd;
        private string ScreenHeight = "480px";
        private TaskAccessRights _taskRights = new();
        private string _deleteConfirmText = string.Empty;
        private bool _deleteAcknowledged;

        private string CompanyDisplayName =>
            string.IsNullOrWhiteSpace(Branding?.Title)
                ? "SmartMind Limited"
                : Branding.Title.Trim();

        private int NotesLength =>
            selectedTask?.Notes?.Length ?? 0;

        private bool CanConfirmTaskDelete =>
            _deleteAcknowledged &&
            string.Equals(_deleteConfirmText?.Trim(), "DELETE", StringComparison.OrdinalIgnoreCase) &&
            taskPendingDelete is not null;

        private int DependencyAlertCount =>
            string.IsNullOrWhiteSpace(selectedTask?.Parentid) && string.IsNullOrWhiteSpace(selectedTask?.Predecessor)
                ? 0
                : 1;

        private string DeleteDependencyImpactText =>
            taskPendingDelete is null
                ? "Dependency review required."
                : string.IsNullOrWhiteSpace(taskPendingDelete.Parentid) && string.IsNullOrWhiteSpace(taskPendingDelete.Predecessor)
                    ? "No parent or predecessor dependency is currently attached."
                    : "This task has dependency references that should be reviewed before deletion.";

        private int TaskRiskScore
        {
            get
            {
                var score = 30;

                score += selectedTask?.Priority switch
                {
                    "Critical" => 35,
                    "High" => 25,
                    "Medium" => 15,
                    "Low" => 5,
                    _ => 10
                };

                if (string.Equals(selectedTask?.Status, "In Progress", StringComparison.OrdinalIgnoreCase))
                    score += 10;

                if (GetTaskProgress(selectedTask) > 0 && GetTaskProgress(selectedTask) < 100)
                    score += 10;

                return Math.Clamp(score, 0, 100);
            }
        }
        private async Task OnTaskEditDialogOpenedAsync()
        {
            _renderTaskNotesEditor = false;
            await InvokeAsync(StateHasChanged);

            await Task.Delay(80);

            _taskNotesEditorRenderKey++;
            _renderTaskNotesEditor = true;

            await InvokeAsync(StateHasChanged);
        }
        private double EditTaskProgressValue
        {
            get => ParseTaskProgress(selectedTask?.Progress);
            set
            {
                if (selectedTask is null)
                    return;

                var safeValue = Math.Clamp(value, 0, 100);

                selectedTask.Progress = safeValue.ToString("0.##", CultureInfo.InvariantCulture);
            }
        }
        private string EditTaskProgressText => $"{EditTaskProgressValue:0.#}%";
        private string EditTaskProgressWidth => $"{EditTaskProgressValue:0.##}%";
        private static double ParseTaskProgress(string? progress)
        {
            if (string.IsNullOrWhiteSpace(progress))
                return 0;

            var cleanValue = progress.Replace("%", "").Trim();

            if (double.TryParse(cleanValue, NumberStyles.Any, CultureInfo.InvariantCulture, out var invariantValue))
                return Math.Clamp(invariantValue, 0, 100);

            if (double.TryParse(cleanValue, NumberStyles.Any, CultureInfo.CurrentCulture, out var currentValue))
                return Math.Clamp(currentValue, 0, 100);

            return 0;
        }
        private static decimal ToDecimalValue(object? value)
        {
            if (value is null)
                return 0m;

            try
            {
                return Convert.ToDecimal(value, CultureInfo.InvariantCulture);
            }
            catch
            {
                return 0m;
            }
        }

        private static decimal ClampPercent(decimal value)
        {
            if (value < 0m)
                return 0m;

            if (value > 100m)
                return 100m;

            return value;
        }

        private static string FormatDuration(decimal? value)
        {
            var days = value ?? 0m;
            return $"{days:0.##} days";
        }

        private static string FormatDuration(decimal value)
        {
            return FormatDuration((decimal?)value);
        }

        private static string FormatWorkHours(decimal? duration)
        {
            var days = duration ?? 0m;
            var hours = days * 8m;

            return $"{hours:0.##} hrs";
        }

        private static string FormatWorkHours(decimal duration)
        {
            return FormatWorkHours((decimal?)duration);
        }

        private static string FormatMoney(decimal? value)
        {
            var amount = value ?? 0m;
            return $"Ksh{amount:N2}";
        }

        private static string FormatMoney(decimal value)
        {
            return FormatMoney((decimal?)value);
        }

        private static decimal GetTaskProgress(TaskModel? task)
        {
            if (task is null)
                return 0m;

            return ClampPercent(ToDecimalValue(task.Progress));
        }

        private static string FormatPercent(decimal value)
        {
            return $"{ClampPercent(value):0.#}%";
        }

        private static string ProgressWidth(decimal value)
        {
            return $"{ClampPercent(value):0.#}%";
        }

        private string DeadlinePressureWidth
        {
            get
            {
                var duration = ToDecimalValue(selectedTask?.BaselineDuration);

                if (duration <= 3m)
                    return "35%";

                if (duration <= 7m)
                    return "55%";

                if (duration <= 14m)
                    return "72%";

                return "88%";
            }
        }
        private static string FormatDate(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToString("dd MMM yyyy")
                : "Not Set";
        }
        private string BudgetHealthWidth
        {
            get
            {
                var cost = ToDecimalValue(selectedTask?.BaselineCost);

                if (cost <= 0m)
                    return "20%";

                if (cost < 100000m)
                    return "47%";

                if (cost < 500000m)
                    return "68%";

                return "84%";
            }
        }
        private string SelectedTaskStatusDisplay
        {
            get => selectedTaskStatusDisplay;
            set
            {
                if (selectedTaskStatusDisplay == value)
                    return;

                selectedTaskStatusDisplay = value;
                _ = ChangeTaskStatusAsync(value);
            }
        }

        private string SearchText
        {
            get => searchText;
            set
            {
                if (searchText == value)
                    return;

                searchText = value ?? string.Empty;
                ApplyClientSideFilters();
            }
        }

        private readonly List<ToastModel> Toast = new()
    {
        new ToastModel{ Title = "Warning!", Content="Fill mandatory fields with correct information", CssClass="e-toast-warning", Icon="e-warning toast-icons" },
        new ToastModel{ Title = "Success!", Content="Submitted successfully.", CssClass="e-toast-success", Icon="e-success toast-icons" },
        new ToastModel{ Title = "Error!", Content="Start Date cannot be later than End Date", CssClass="e-toast-danger", Icon="e-error toast-icons" },
        new ToastModel{ Title = "Deleted!", Content="Task deleted successfully.", CssClass="e-toast-success", Icon="e-success toast-icons" }
    };

        protected override async Task OnInitializedAsync()
        {
            await LoadRightsAsync();
            await LoadTasksAsync();
        }
        private async Task LoadRightsAsync()
        {
            try
            {
                _taskRights = await TaskService.GetCurrentUserRightsAsync();
            }
            catch
            {
                _taskRights = new TaskAccessRights();
            }
        }
        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (!firstRender)
                return;

            var height = await JS.InvokeAsync<int>("getViewportHeight");
            var adjustedHeight = height - 300;
            ScreenHeight = $"{adjustedHeight}px";
            StateHasChanged();
        }

        private async Task LoadTasksAsync()
        {
            if (!_taskRights.CanView)
            {
                allTasks = new List<TaskModel>();
                taskmodel = new List<TaskModel>();
                return;
            }

            try
            {
                allTasks = (await TaskService.GetTasksAsync(selectedTaskStatus)).ToList();
                ApplyClientSideFilters();
            }
            catch (Exception ex)
            {
                allTasks = new List<TaskModel>();
                taskmodel = new List<TaskModel>();

                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Load Failed",
                        Content = ex.Message,
                        CssClass = "e-toast-danger",
                        Icon = "e-error toast-icons"
                    });
                }
            }
        }
        private void ApplyClientSideFilters()
        {
            IEnumerable<TaskModel> filtered = allTasks;

            if (dateRangeStart.HasValue && dateRangeEnd.HasValue)
            {
                var start = dateRangeStart.Value.Date;
                var end = dateRangeEnd.Value.Date;

                filtered = filtered.Where(t =>
                    t.BaselineStartDate.HasValue &&
                    t.BaselineEndDate.HasValue &&
                    t.BaselineStartDate.Value.Date <= end &&
                    t.BaselineEndDate.Value.Date >= start);
            }

            if (!string.IsNullOrWhiteSpace(searchText))
            {
                var term = searchText.Trim();

                filtered = filtered.Where(t =>
                    (!string.IsNullOrWhiteSpace(t.Id) && t.Id.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(t.Name) && t.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(t.Status) && t.Status.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (!string.IsNullOrWhiteSpace(t.Priority) && t.Priority.Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            taskmodel = filtered.ToList();

            // Console.WriteLine($"TASK DEBUG: allTasks={allTasks.Count}, taskmodel={taskmodel.Count}, roots={taskmodel.Count(x => string.IsNullOrWhiteSpace(x.Parentid))}");
        }
        private async Task ChangeTaskStatusAsync(string value)
        {
            selectedTaskStatus = value == "All Tasks" ? null : value;
            await LoadTasksAsync();
        }

        private async Task RangeSelectHandler(RangePickerEventArgs<DateTime?> args)
        {
            dateRangeStart = args.StartDate;
            dateRangeEnd = args.EndDate;
            ApplyClientSideFilters();
            await Task.CompletedTask;
        }

        private void NavigateToNewTask()
        {
            NavigationManager.NavigateTo("/Newtask");
        }

        private void RowSelectHandler(RowSelectEventArgs<TaskModel> args)
        {
            selectedTask = args.Data;
            isDialogVisible = false;
        }

        private async Task OpenEditDialog(TaskModel task)
        {
            if (!_taskRights.CanUpdate)
                return;

            selectedTask = new TaskModel
            {
                Id = task.Id,
                ProjectCode = task.ProjectCode,
                Name = task.Name,
                Status = task.Status,
                Priority = task.Priority,
                BaselineStartDate = task.BaselineStartDate,
                BaselineEndDate = task.BaselineEndDate,
                Parentid = task.Parentid,
                Predecessor = task.Predecessor,
                BaselineCost = task.BaselineCost,
                BaselineDuration = task.BaselineDuration,
                Notes = task.Notes,
                TaskType = task.TaskType
            };

            await PrepareParentDropdownAsync();

            _renderTaskNotesEditor = false;
            isDialogVisible = true;
            StateHasChanged();
        }

        private async Task PrepareParentDropdownAsync()
        {
            taskidmodel = (await TaskService.GetParentTaskOptionsAsync(selectedTask.Id)).ToList();

            var noneOption = taskidmodel.FirstOrDefault(x => string.IsNullOrWhiteSpace(x.ID));

            if (noneOption is null)
            {
                noneOption = new TaskIDModel { ID = "", Name = "None" };
                taskidmodel.Insert(0, noneOption);
            }

            selectedTask.Parentid ??= noneOption.ID;
            selectedTask.Predecessor ??= string.Empty;
        }

        private void CollectDescendants(string parentId, Dictionary<string, List<TaskIDModel>> taskMap, HashSet<string> result)
        {
            if (taskMap.TryGetValue(parentId, out var children))
            {
                foreach (var child in children)
                {
                    if (child.ID != null && result.Add(child.ID))
                    {
                        CollectDescendants(child.ID, taskMap, result);
                    }
                }
            }
        }

        private void OpenDeleteDialog(TaskModel task)
        {
            if (!_taskRights.CanDelete)
                return;

            taskPendingDelete = task;
            _deleteConfirmText = string.Empty;
            _deleteAcknowledged = false;
            isDeleteDialogVisible = true;
        }

        private void CloseDeleteDialog()
        {
            isDeleteDialogVisible = false;
            taskPendingDelete = null;
            _deleteConfirmText = string.Empty;
            _deleteAcknowledged = false;
        }
        private static string DisplayText(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? "Not Set" : value.Trim();
        }

        private static string DisplayTaskCode(string? taskId)
        {
            return string.IsNullOrWhiteSpace(taskId)
                ? "TSK-0000"
                : $"TSK-{taskId.Trim().PadLeft(4, '0')}";
        }


        // private static double GetTaskProgress(TaskModel? task)
        // {
        //     if (task is null)
        //         return 0;

        //     try
        //     {
        //         var progressValue = task.Progress;

        //         if (progressValue is null)
        //             return 0;

        //         if (double.TryParse(progressValue.ToString(), out var progress))
        //             return Math.Clamp(progress, 0, 100);

        //         return 0;
        //     }
        //     catch
        //     {
        //         return 0;
        //     }
        // }

        private static string FormatPercent(double value)
        {
            return $"{Math.Clamp(value, 0, 100):0.#}%";
        }

        private string GetParentName(TaskModel? task)
        {
            if (task is null || string.IsNullOrWhiteSpace(task.Parentid))
                return "None";

            var parent = allTasks.FirstOrDefault(x =>
                string.Equals(x.Id, task.Parentid, StringComparison.OrdinalIgnoreCase));

            return string.IsNullOrWhiteSpace(parent?.Name)
                ? task.Parentid
                : parent.Name;
        }

        private string GetRiskLabel()
        {
            return TaskRiskScore switch
            {
                >= 75 => "High",
                >= 50 => "Medium",
                _ => "Low"
            };
        }

        private string GetRiskBadgeClass()
        {
            return TaskRiskScore switch
            {
                >= 75 => "task-risk-badge high",
                >= 50 => "task-risk-badge medium",
                _ => "task-risk-badge low"
            };
        }

        private string GetRiskSummary()
        {
            return TaskRiskScore switch
            {
                >= 75 => "High risk task",
                >= 50 => "Moderate risk task",
                _ => "Low risk task"
            };
        }

        private string GetDeadlineLabel()
        {
            return selectedTask.BaselineDuration switch
            {
                <= 3 => "Low",
                <= 7 => "Medium",
                _ => "High"
            };
        }

        private string DisplayDependencyText()
        {
            if (string.IsNullOrWhiteSpace(selectedTask.Parentid) &&
                string.IsNullOrWhiteSpace(selectedTask.Predecessor))
            {
                return "No dependencies";
            }

            if (!string.IsNullOrWhiteSpace(selectedTask.Parentid) &&
                !string.IsNullOrWhiteSpace(selectedTask.Predecessor))
            {
                return "Parent + predecessor";
            }

            return !string.IsNullOrWhiteSpace(selectedTask.Parentid)
                ? "Parent linked"
                : "Predecessor linked";
        }
        private async Task ConfirmDeleteAsync()
        {
            if (taskPendingDelete is null || string.IsNullOrWhiteSpace(taskPendingDelete.Id))
                return;

            try
            {
                await TaskService.DeleteTaskAsync(taskPendingDelete.Id);

                CloseDeleteDialog();

                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Deleted!",
                        Content = "Task deleted successfully.",
                        CssClass = "e-toast-success",
                        Icon = "e-success toast-icons"
                    });
                }

                await LoadTasksAsync();
            }
            catch (Exception ex)
            {
                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Delete Failed",
                        Content = ex.Message,
                        CssClass = "e-toast-danger",
                        Icon = "e-error toast-icons"
                    });
                }
            }
        }
        private async Task ValidateBaselineDates(ChangedEventArgs<DateTime?> args)
        {
            if (!selectedTask.BaselineStartDate.HasValue ||
                !selectedTask.BaselineEndDate.HasValue)
            {
                selectedTask.BaselineDuration = 0m;
                await InvokeAsync(StateHasChanged);
                return;
            }

            var startDate = selectedTask.BaselineStartDate.Value.Date;
            var endDate = selectedTask.BaselineEndDate.Value.Date;

            if (startDate > endDate)
            {
                if (ToastObj is not null)
                    await ToastObj.ShowAsync(Toast[2]);

                selectedTask.BaselineEndDate = null;
                selectedTask.BaselineDuration = 0m;

                await InvokeAsync(StateHasChanged);
                return;
            }

            // Inclusive calendar duration:
            // Jan 17 to Jan 23 = 7 days
            // Jan 02 to Jan 10 = 9 days
            selectedTask.BaselineDuration = Convert.ToDecimal((endDate - startDate).TotalDays + 1);

            await InvokeAsync(StateHasChanged);
        }

        private async Task OnDialogSave()
        {
            if (!_taskRights.CanUpdate)
            {
                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Access Denied",
                        Content = "You do not have rights to update tasks.",
                        CssClass = "e-toast-danger",
                        Icon = "e-error toast-icons"
                    });
                }

                return;
            }

            try
            {
                await TaskService.UpdateTaskAsync(selectedTask);

                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Success!",
                        Content = "Task updated successfully.",
                        CssClass = "e-toast-success",
                        Icon = "e-success toast-icons"
                    });
                }

                isDialogVisible = false;
                await LoadTasksAsync();
            }
            catch (Exception ex)
            {
                if (ToastObj is not null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Update Failed",
                        Content = ex.Message,
                        CssClass = "e-toast-danger",
                        Icon = "e-error toast-icons"
                    });
                }
            }
        }

        private async Task OnDialogCancel()
        {
            isDialogVisible = false;
            await LoadTasksAsync();
        }

        private async Task OnDialogClose()
        {
            isDialogVisible = false;
            await LoadTasksAsync();
        }

        private string GetStatusChipClass(string? status) => status switch
        {
            "Completed" => "status-chip status-chip-completed",
            "In Progress" => "status-chip status-chip-progress",
            "Not Started" => "status-chip status-chip-notstarted",
            _ => "status-chip"
        };

        private string GetPriorityChipClass(string? priority) => priority switch
        {
            "Low" => "priority-chip priority-low",
            "Medium" => "priority-chip priority-medium",
            "High" => "priority-chip priority-high",
            "Critical" => "priority-chip priority-critical",
            _ => "priority-chip"
        };
    }
}