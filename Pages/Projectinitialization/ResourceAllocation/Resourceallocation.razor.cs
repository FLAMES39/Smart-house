using Dynamic;
using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using MudBlazor;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using Syncfusion.Blazor.Calendars;
using Syncfusion.Blazor.Gantt;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Navigations;
using Syncfusion.Blazor.Notifications;
using static SmartHouse.Pages.Projectinitialization.Resources.Dtos.ResourceAllocationLifecycleDtos;

namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation
{
    public partial class Resourceallocation
    {
        private Boolean IsCheck { get; set; } = true;
        private double[] Spacing = new double[] { 15, 15 };
        private double Ratio = 160 / 100;
        SfToast ToastObj;
        string media = "someValue"; // Declare 'media' variable
        private string ToastPosition = "Right";
        SfGantt<DynamicDictionary> GanttChart;
        public SfGantt<TaskInfoModel> Gantt;
        //private SmartHouse.Pages.PublicClass.PublicClass publicClassInstance = new();
        [Inject] private IProjectContextService ProjectContextService { get; set; } = default!;
        DateTime ProjectStart;
        DateTime ProjectEnd;
        Double Timeworkaday;
        String SelectedProjectcode;
        private bool ShowOverallocation { get; set; } = true;
        private List<ResourceInfoModel> ResourceCollection = new List<ResourceInfoModel>();
        private List<AssignmentModel> AssignmentCollection = new List<AssignmentModel>();
        private List<ResourceAssignmentViewModel> ResourceAssignmentCollection = new();
        private ResourceAssignmentViewModel ResourceAssignmentviewModel = new ResourceAssignmentViewModel();
        public List<TaskInfoModel> TaskCollection { get; set; } = new List<TaskInfoModel>();
        public List<TaskInfoModel> TaskCollectionForAssignment { get; set; } = new List<TaskInfoModel>();
        private bool isDialogVisible = false;
        private TaskInfoModel SelectedTask = new TaskInfoModel();
        private List<TaskInfoModel> taskinfmodel;
        public List<object> Toolbaritems { get; set; }
        private bool IsGanttLoading { get; set; } = true;
        private bool Check { get; set; } = false;
        private ViewType viewType { get; set; } = ViewType.ProjectView;
        private bool taskbarUpdate = true;
        private List<PredecessorModel> TaskOptions = new List<PredecessorModel>();
        private List<TaskInfoModel> AllTaskNames = new List<TaskInfoModel>();
        private List<int> TaskIds = new List<int>(); // List of available task IDs
        private string SelectedTaskId;
        private List<AssignmentModel> SelectedTaskIdCollection { get; set; } = new();
        public string OffSetDisplay { get; set; } // Original property (assumed to be string)
        private int? EditingTaskId { get; set; }
        private ValidationRules UnitRules = new ValidationRules { Min = 1, Required = true };
        private double accumulatedtotalSelectedUnits = 0.0;
        private double? SelectedResourceUnits;
        private string ScreenHeight = "590px"; // default
        private string selectedTaskStatus = "Active"; // Default value
        private List<PredecessorModel> CollectedDependencies = new();
        private List<ResourceAssignmentViewModel> CollectedResourcesAssignment = new();
        private int tempId = -1;
        private List<TaskInfoModel> FilteredTaskCollection { get; set; } = new();
        private int? SelectedResourceFilterId;
        private DateTime? AllocationStartDate;
        private DateTime? AllocationEndDate;
        private string AllocationSearchText = string.Empty;
        [Inject] private PermissionHelper PermissionHelper { get; set; } = default!;
        [Inject] private ICurrentUserService CurrentUserService { get; set; } = default!;

        private const string ResourceAllocationRightCode = "resourceallocation";

        private bool _canViewAllResourceAllocation;
        private bool _canManageResourceAllocation;
        private int? _currentResourceId;
        private bool _isAllocationDrawerVisible;
        private bool _isAllocationLifecycleLoading;
        private bool _isDeactivateDialogVisible;
        private bool _isReassignDialogVisible;
        private bool _isLifecycleSubmitting;

        private string _activeDrawerTab = "allocations";

        private TaskInfoModel? _selectedLifecycleTask;
        private AllocationSnapshot? _selectedAllocation;

        private List<AllocationSnapshot> _activeAllocationSnapshots = new();
        private List<AllocationResourceOption> _replacementResourceOptions = new();
        private List<AllocationHistoryRow> _allocationHistoryRows = new();

        private AllocationLifecycleFormModel _allocationRequestForm = new();

        private readonly List<AllocationContinuityOption> _continuityOptions = new()
        {
            new AllocationContinuityOption { Text = "Normal Reassignment", Value = "Normal" },
            new AllocationContinuityOption { Text = "Started Task Handover", Value = "Handover" },
            new AllocationContinuityOption { Text = "Transfer Continuity", Value = "TransferContinuity" },
            new AllocationContinuityOption { Text = "Offboarding Continuity", Value = "OffboardingContinuity" }
        };

        private sealed class AllocationLifecycleFormModel
        {
            public int? NewResourceId { get; set; }
            public decimal? NewUnit { get; set; }
            public string ContinuityMode { get; set; } = "Normal";
            public string Reason { get; set; } = string.Empty;
            public string? Remarks { get; set; }
        }

        private sealed class AllocationContinuityOption
        {
            public string Text { get; set; } = string.Empty;
            public string Value { get; set; } = string.Empty;
        }

        private List<ToastModel> Toast = new List<ToastModel>
        {
            new ToastModel{ Title = "Warning!", Content="To proceed, select a task not a resource", CssClass="e-toast-warning", Icon="e-warning toast-icons" },
            new ToastModel{ Title = "Warning!", Content="Select a task to allocate", CssClass="e-toast-warning", Icon="e-warning toast-icons" },
            new ToastModel{ Title = "Success!", Content="Submitted successfully.", CssClass="e-toast-success", Icon="e-success toast-icons" },
            new ToastModel{ Title = "Error!", Content="Start Date cannot be later than End Date", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Information!", Content="...............", CssClass="e-toast-info", Icon="e-info toast-icons" },
            new ToastModel{ Title = "Warning!", Content="Unit value exceeds the permissible limit for this resource", CssClass="e-toast-warning", Icon="e-warning toast-icons" },
            new ToastModel{ Title = "Warning!", Content="Exceeds limit due to existing assignments", CssClass="e-toast-warning", Icon="e-warning toast-icons" },
            new ToastModel{ Title = "Error!", Content="Start Date cannot be later than End Date", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Error!", Content="No resource is allocated to this task", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Error!", Content="Please Allocate Resource units", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Validation Failed", Content="Invalid or circular dependency detected.", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Validation Failed", Content="Task dates do not satisfy dependency constraints.", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Change blocked", Content="Task has dependent tasks that rely on its date.", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Update not applied", Content="Predecessor tasks must be 100% complete.", CssClass="e-toast-danger", Icon="e-error toast-icons" },
            new ToastModel{ Title = "Update not applied", Content="Predecessor tasks must have at least 1% progress.", CssClass="e-toast-danger", Icon="e-error toast-icons" }
        };

        public List<PredecessorModel> TypeOptions = new()
        {
        new PredecessorModel { TypeText = "Finish-Start", TypeValue = "Finish-Start" },
        new PredecessorModel { TypeText = "Start-Start", TypeValue = "Start-Start" },
        new PredecessorModel { TypeText = "Finish-Finish", TypeValue = "Finish-Finish" },
        new PredecessorModel { TypeText = "Start-Finish", TypeValue = "Start-Finish" }
        };

        private int TryParseInt(object value)
        {
            if (int.TryParse(value?.ToString(), out int result))
                return result;
            return 0; // or throw/log an error, depending on your needs
        }

        private int? TryParseNullableInt(object value)
        {
            if (int.TryParse(value?.ToString(), out int result))
                return result;
            return null; // Return null if the value is invalid or not present
        }

        private double? TryParseDouble(object value)
        {
            if (double.TryParse(value?.ToString(), out double result))
            {
                if (double.IsInfinity(result) || double.IsNaN(result))
                {
                    return null;
                }
                return result;
            }
            return null;
        }

        private DateTime? TryParseDateTime(object value)
        {
            if (DateTime.TryParse(value?.ToString(), out DateTime result))
                return result;
            return null;
        }

        protected override async Task OnAfterRenderAsync(bool firstRender)
        {
            if (firstRender)
            {
                var height = await JS.InvokeAsync<int>("getViewportHeight");
                // Subtract header/footer or adjust margin as needed (e.g., 100px buffer)
                int adjustedHeight = height - 190;
                ScreenHeight = $"{adjustedHeight}px";
                StateHasChanged(); // re-render component with new height
            }
        }
        private async Task OpenAllocationDrawerAsync(TaskInfoModel row)
        {
            if (row is null || !row.Id.HasValue)
            {
                await ShowLifecycleToastAsync("Selection Required", "Select a valid task first.", "e-toast-warning", "e-warning toast-icons");
                return;
            }

            _selectedLifecycleTask = row;
            _activeDrawerTab = "allocations";
            _isAllocationDrawerVisible = true;

            await LoadAllocationLifecyclePanelAsync();
        }

        private async Task OpenReassignFromRowAsync(TaskInfoModel row)
        {
            await OpenAllocationDrawerAsync(row);

            if (_activeAllocationSnapshots.Count == 1)
            {
                await OpenReassignDialogAsync(_activeAllocationSnapshots[0]);
                return;
            }

            _activeDrawerTab = "reassign";
        }

        private async Task OpenDeactivateFromRowAsync(TaskInfoModel row)
        {
            await OpenAllocationDrawerAsync(row);

            if (_activeAllocationSnapshots.Count == 1)
            {
                await OpenDeactivateDialogAsync(_activeAllocationSnapshots[0]);
                return;
            }

            _activeDrawerTab = "deactivate";
        }

        private async Task OpenAllocationHistoryAsync(TaskInfoModel row)
        {
            await OpenAllocationDrawerAsync(row);
            _activeDrawerTab = "history";
        }

        private async Task LoadAllocationLifecyclePanelAsync()
        {
            if (_selectedLifecycleTask is null || !_selectedLifecycleTask.Id.HasValue)
                return;

            var projectCode = ResolveLifecycleProjectCode(_selectedLifecycleTask);
            var taskId = _selectedLifecycleTask.Id.Value;

            _isAllocationLifecycleLoading = true;

            try
            {
                _activeAllocationSnapshots = (await AllocationLifecycleService
                    .GetActiveAllocationsForTaskAsync(projectCode, taskId))
                    .ToList();

                _allocationHistoryRows = (await AllocationLifecycleService
                    .GetHistoryAsync(projectCode, taskId))
                    .ToList();
            }
            catch (Exception ex)
            {
                _activeAllocationSnapshots.Clear();
                _allocationHistoryRows.Clear();

                await ShowLifecycleToastAsync(
                    "Allocation Load Failed",
                    ex.Message,
                    "e-toast-danger",
                    "e-error toast-icons");
            }
            finally
            {
                _isAllocationLifecycleLoading = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        private async Task OpenDeactivateDialogAsync(AllocationSnapshot allocation)
        {
            if (allocation is null)
                return;

            _selectedAllocation = allocation;

            _allocationRequestForm = new AllocationLifecycleFormModel
            {
                NewUnit = allocation.Unit,
                ContinuityMode = "Normal"
            };

            _isDeactivateDialogVisible = true;

            if (allocation.HasStarted)
            {
                await ShowLifecycleToastAsync(
                    "Deactivation Blocked",
                    "This task has already started. Use reassignment or handover instead.",
                    "e-toast-warning",
                    "e-warning toast-icons");
            }
        }

        private async Task OpenReassignDialogAsync(AllocationSnapshot allocation)
        {
            if (allocation is null)
                return;

            _selectedAllocation = allocation;

            _allocationRequestForm = new AllocationLifecycleFormModel
            {
                NewUnit = allocation.Unit,
                ContinuityMode = allocation.HasStarted ? "Handover" : "Normal"
            };

            _replacementResourceOptions = (await AllocationLifecycleService
                .GetReplacementResourceOptionsAsync(allocation.ProjectCode, allocation.ResourceId))
                .ToList();

            _isReassignDialogVisible = true;

            await InvokeAsync(StateHasChanged);
        }

        private async Task SubmitDeactivateAllocationRequestAsync()
        {
            if (_selectedAllocation is null)
                return;

            if (_selectedAllocation.HasStarted)
            {
                await ShowLifecycleToastAsync(
                    "Deactivation Blocked",
                    "This task has already started. Use reassignment or handover instead.",
                    "e-toast-warning",
                    "e-warning toast-icons");
                return;
            }

            if (string.IsNullOrWhiteSpace(_allocationRequestForm.Reason))
            {
                await ShowLifecycleToastAsync(
                    "Reason Required",
                    "Enter the reason for deactivating this allocation.",
                    "e-toast-warning",
                    "e-warning toast-icons");
                return;
            }

            _isLifecycleSubmitting = true;

            try
            {
                var result = await AllocationLifecycleService.SubmitDeactivateAllocationAsync(
                    new AllocationLifecycleSubmitRequest
                    {
                        ProjectCode = _selectedAllocation.ProjectCode,
                        TaskId = _selectedAllocation.TaskId,
                        ResourceId = _selectedAllocation.ResourceId,
                        Reason = _allocationRequestForm.Reason.Trim(),
                        Remarks = NormalizeUiOptional(_allocationRequestForm.Remarks),
                        ContinuityMode = "Normal"
                    });

                if (!result.Succeeded)
                {
                    await ShowLifecycleToastAsync(
                        "Request Not Submitted",
                        result.Message,
                        "e-toast-warning",
                        "e-warning toast-icons");
                    return;
                }

                await ShowLifecycleToastAsync(
                    "Request Submitted",
                    $"{result.RequestNo} has been sent for approval.",
                    "e-toast-success",
                    "e-success toast-icons");

                _isDeactivateDialogVisible = false;

                await RefreshAllocationLifecycleAndGanttAsync();
            }
            catch (Exception ex)
            {
                await ShowLifecycleToastAsync(
                    "Submission Failed",
                    ex.Message,
                    "e-toast-danger",
                    "e-error toast-icons");
            }
            finally
            {
                _isLifecycleSubmitting = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        private async Task SubmitReassignAllocationRequestAsync()
        {
            if (_selectedAllocation is null)
                return;

            if (!_allocationRequestForm.NewResourceId.HasValue || _allocationRequestForm.NewResourceId.Value <= 0)
            {
                await ShowLifecycleToastAsync(
                    "Replacement Required",
                    "Select the replacement resource.",
                    "e-toast-warning",
                    "e-warning toast-icons");
                return;
            }

            if (string.IsNullOrWhiteSpace(_allocationRequestForm.Reason))
            {
                await ShowLifecycleToastAsync(
                    "Reason Required",
                    "Enter the reason for reassigning this allocation.",
                    "e-toast-warning",
                    "e-warning toast-icons");
                return;
            }

            _isLifecycleSubmitting = true;

            try
            {
                var requestType = _selectedAllocation.HasStarted
                    ? "Handover"
                    : "Reassign";

                var result = await AllocationLifecycleService.SubmitReassignAllocationAsync(
                    new AllocationLifecycleSubmitRequest
                    {
                        ProjectCode = _selectedAllocation.ProjectCode,
                        TaskId = _selectedAllocation.TaskId,
                        ResourceId = _selectedAllocation.ResourceId,
                        RequestType = requestType,
                        NewResourceId = _allocationRequestForm.NewResourceId,
                        NewUnit = _allocationRequestForm.NewUnit ?? _selectedAllocation.Unit,
                        ContinuityMode = _allocationRequestForm.ContinuityMode,
                        Reason = _allocationRequestForm.Reason.Trim(),
                        Remarks = NormalizeUiOptional(_allocationRequestForm.Remarks)
                    });

                if (!result.Succeeded)
                {
                    await ShowLifecycleToastAsync(
                        "Request Not Submitted",
                        result.Message,
                        "e-toast-warning",
                        "e-warning toast-icons");
                    return;
                }

                await ShowLifecycleToastAsync(
                    "Request Submitted",
                    $"{result.RequestNo} has been sent for approval.",
                    "e-toast-success",
                    "e-success toast-icons");

                _isReassignDialogVisible = false;

                await RefreshAllocationLifecycleAndGanttAsync();
            }
            catch (Exception ex)
            {
                await ShowLifecycleToastAsync(
                    "Submission Failed",
                    ex.Message,
                    "e-toast-danger",
                    "e-error toast-icons");
            }
            finally
            {
                _isLifecycleSubmitting = false;
                await InvokeAsync(StateHasChanged);
            }
        }

        private async Task RefreshAllocationLifecycleAndGanttAsync()
        {
            await LoadGanttDataAsync();

            if (_selectedLifecycleTask is not null)
            {
                var refreshedTask = TaskCollection.FirstOrDefault(x =>
                    x.Id == _selectedLifecycleTask.Id &&
                    x.ProjectCode == _selectedLifecycleTask.ProjectCode);

                if (refreshedTask is not null)
                    _selectedLifecycleTask = refreshedTask;

                await LoadAllocationLifecyclePanelAsync();
            }

            if (Gantt is not null)
            {
                await Gantt.RefreshAsync();
            }
        }

        private void CloseAllocationDrawer()
        {
            _isAllocationDrawerVisible = false;
            _selectedLifecycleTask = null;
            _selectedAllocation = null;
            _activeAllocationSnapshots.Clear();
            _allocationHistoryRows.Clear();
            _replacementResourceOptions.Clear();
        }

        private void CloseDeactivateDialog()
        {
            _isDeactivateDialogVisible = false;
            _selectedAllocation = null;
            _allocationRequestForm = new AllocationLifecycleFormModel();
        }

        private void CloseReassignDialog()
        {
            _isReassignDialogVisible = false;
            _selectedAllocation = null;
            _replacementResourceOptions.Clear();
            _allocationRequestForm = new AllocationLifecycleFormModel();
        }

        private void SetDrawerTab(string tab)
        {
            _activeDrawerTab = tab;
        }

        private string GetDrawerTabClass(string tab)
        {
            return _activeDrawerTab == tab
                ? "drawer-tab active"
                : "drawer-tab";
        }

        private int ResolveLifecycleProjectCode(TaskInfoModel task)
        {
            if (task.ProjectCode.HasValue && task.ProjectCode.Value > 0)
                return task.ProjectCode.Value;

            if (int.TryParse(SelectedProjectcode, out var selectedProjectCode) && selectedProjectCode > 0)
                return selectedProjectCode;

            throw new InvalidOperationException("Project code could not be resolved for this task.");
        }

        private static string? NormalizeUiOptional(string? value)
        {
            return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
        }

        private static string GetInitials(string? value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return "NA";

            var parts = value.Trim()
                .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

            if (parts.Length == 1)
                return parts[0].Length >= 2
                    ? parts[0][..2].ToUpperInvariant()
                    : parts[0].ToUpperInvariant();

            return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
        }

        private static string GetProgressWidthStyle(decimal progress)
        {
            var safe = Math.Clamp(progress, 0, 100);
            return $"width:{safe:N0}%;";
        }

        private static string GetLifecycleStatusClass(string? status)
        {
            var value = status?.Trim().ToLowerInvariant() ?? string.Empty;

            return value switch
            {
                "completed" => "drawer-status-chip completed",
                "in progress" => "drawer-status-chip in-progress",
                "not started" => "drawer-status-chip not-started",
                _ => "drawer-status-chip neutral"
            };
        }

        private static string GetAllocationStatusClass(string? status)
        {
            var value = status?.Trim().ToLowerInvariant() ?? string.Empty;

            return value switch
            {
                "active" => "allocation-status-chip active",
                "pending reassignment" => "allocation-status-chip pending",
                "pending deactivation" => "allocation-status-chip pending",
                "reassigned" => "allocation-status-chip reassigned",
                "deactivated" => "allocation-status-chip deactivated",
                _ => "allocation-status-chip neutral"
            };
        }

        private async Task ShowLifecycleToastAsync(
            string title,
            string content,
            string cssClass,
            string icon)
        {
            if (ToastObj is null)
                return;

            await ToastObj.ShowAsync(new ToastModel
            {
                Title = title,
                Content = content,
                CssClass = cssClass,
                Icon = icon
            });
        }
        private List<Syncfusion.Blazor.Gantt.GanttDayWorkingTime> DayTimes = new()
        {
          new Syncfusion.Blazor.Gantt.GanttDayWorkingTime { From = 0.0, To = 23.00 }
        };

        private string[] FullWorkWeek = new[]
        {
         "Sunday", "Monday", "Tuesday", "Wednesday", "Thursday", "Friday", "Saturday"
        };

        private double SafeDivideHelper(double numerator, double denominator, double fallback = 0)
        {
            return denominator == 0 ? fallback : numerator / denominator;
        }

        private void OnGridActionComplete(ActionEventArgs<ResourceAssignmentViewModel> args)
        {
            if (args.RequestType == Syncfusion.Blazor.Grids.Action.Save)
            {
                var updatedItem = args.Data;
                var resourceId = updatedItem.ResourceId;

                // Find original assignment in the UI collection
                var original = ResourceAssignmentCollection.FirstOrDefault(r => r.ResourceId == resourceId);
                if (original == null) return;

                // Check if this resource is selected for the current task
                var isSelected = AssignmentCollection.Any(a =>
                    a.ResourceId == resourceId &&
                    a.TaskId == SelectedTask.Id &&
                    a.IsSelected);

                if (!isSelected)
                {
                    // Cancel the save by resetting value
                    updatedItem.Unit = original.Unit;
                    return;
                }

                double oldUnit = original.Unit;

                // Get the resource's max units
                var resource = ResourceCollection.FirstOrDefault(r => r.Id == resourceId);
                if (resource == null) return;

                // Calculate total units assigned to this resource (excluding current task)
                double otherTasksUnit = AssignmentCollection
                    .Where(a => a.ResourceId == resourceId && a.TaskId != SelectedTask.Id)
                    .Sum(a => a.Unit);

                double availableUnit = resource.MaxUnit - otherTasksUnit;

                // Validation: Exceeds total max unit
                if (updatedItem.Unit > resource.MaxUnit)
                {
                    original.Unit = availableUnit;
                    ToastObj.ShowAsync(Toast[5]); // "exceeds resource limit"
                }
                // Validation: Exceeds remaining available units
                else if (updatedItem.Unit > availableUnit)
                {
                    original.Unit = availableUnit;
                    ToastObj.ShowAsync(Toast[6]); // "not enough available units"
                }
                else
                {
                    original.Unit = updatedItem.Unit;
                }

                // Update accumulated units
                double changeInUnit = original.Unit - oldUnit;
                accumulatedtotalSelectedUnits += changeInUnit;

                // Update or add in AssignmentCollection
                var assignment = AssignmentCollection.FirstOrDefault(a => a.ResourceId == resourceId && a.TaskId == SelectedTask.Id);
                if (assignment != null)
                {
                    assignment.Unit = original.Unit;
                }
                else
                {
                    AssignmentCollection.Add(new AssignmentModel
                    {
                        ResourceId = resourceId,
                        TaskId = SelectedTask.Id ?? 0,
                        Unit = original.Unit,
                        IsSelected = true
                    });
                }

                // Refresh the UI
                ResourceAssignmentCollection = new List<ResourceAssignmentViewModel>(ResourceAssignmentCollection);

                // Optional: recalc total selected units for this task
                var totalSelectedUnits = AssignmentCollection
                    .Where(a => a.TaskId == SelectedTask.Id && a.IsSelected)
                    .Sum(a => a.Unit);

                Console.WriteLine("Total units: " + totalSelectedUnits);

                // Update progress
                OnProgressChanged(SelectedTask.Progress);
                StateHasChanged();
            }
        }
        private async Task LoadAccessModeAsync()
        {
            _canViewAllResourceAllocation =
                await PermissionHelper.HasPermissionAsync(ResourceAllocationRightCode, UserAccessRight.View);

            _canManageResourceAllocation =
                await PermissionHelper.HasPermissionAsync(ResourceAllocationRightCode, UserAccessRight.Create) ||
                await PermissionHelper.HasPermissionAsync(ResourceAllocationRightCode, UserAccessRight.Edit) ||
                await PermissionHelper.HasPermissionAsync(ResourceAllocationRightCode, UserAccessRight.Delete) ||
                await PermissionHelper.HasPermissionAsync(ResourceAllocationRightCode, UserAccessRight.Approve);

            var currentUser = await CurrentUserService.GetCurrentUserAsync();

            _currentResourceId = currentUser.IsAuthenticated &&
                                 int.TryParse(currentUser.UserId, out var resourceId)
                ? resourceId
                : null;
        }

        private void OnProgressChanged(double value)
        {
            if (SelectedTask != null)
            {
                SelectedTask.Progress = value;
                CalculateValuesFrom("Progress");
            }
        }

        private void OnWorkChanged(double? value)
        {
            if (value.HasValue)
            {
                SelectedTask.Work = value;
                CalculateValuesFrom("Work");
            }
        }


        private void CalculateValuesFrom(string changedField)
        {
            var task = SelectedTask;

            if (task == null || accumulatedtotalSelectedUnits == 0)
            {
                this.ToastObj.ShowAsync(Toast[8]);
                return;
            }
            switch (task.TaskType)
            {
                case "FixedWork":
                    if (changedField == "Progress" && task.Work >= 0)
                    {
                        task.Duration = Math.Round(SafeDivideHelper(task.Work.Value, (task.Progress / accumulatedtotalSelectedUnits)) / Timeworkaday, 2);

                        OnDurationChanged(SelectedTask.Duration);
                    }
                    else if (changedField == "Duration" && task.Duration >= 0 && task.Work >= 0)
                    {
                        task.Progress = Math.Round((task.Work.Value /(task.Duration.Value*Timeworkaday)) * accumulatedtotalSelectedUnits, 2);
                    }
                    else if (changedField == "Work" && task.Work >= 0)
                    {
                        task.Duration = Math.Round(SafeDivideHelper(task.Work.Value, (task.Progress / accumulatedtotalSelectedUnits)) / Timeworkaday, 2);
                        OnDurationChanged(SelectedTask.Duration);
                    }
                    break;

                case "FixedDuration":
                    if (changedField == "Work" && task.Duration >= 0 && task.Work >= 0)
                    {
                        task.Progress = Math.Round((task.Work.Value /(task.Duration.Value*Timeworkaday)) * accumulatedtotalSelectedUnits, 2);
                    }
                    else if (changedField == "Progress" && task.Work >= 0 && task.Duration >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    else if (changedField == "Duration" && task.Duration >= 0 && task.Work >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    break;

                case "FixedUnits":
                    if (changedField == "Duration" && task.Duration >= 0 && task.Work >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    else if (changedField == "Work" && task.Work >= 0)
                    {
                        task.Duration = Math.Round(SafeDivideHelper(task.Work.Value, (task.Progress / accumulatedtotalSelectedUnits)) / Timeworkaday, 2);
                        OnDurationChanged(SelectedTask.Duration);
                    }
                    else if (changedField == "Progress" && task.Work >= 0 && task.Duration >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    break;

                case "Non-Fixed":
                default:
                    if (changedField == "Duration" && task.Duration >= 0 && task.Work >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    else if (changedField == "Work" && task.Work >= 0)
                    {
                        task.Duration = Math.Round(SafeDivideHelper(task.Work.Value, (task.Progress / accumulatedtotalSelectedUnits)) / Timeworkaday, 2);
                        OnDurationChanged(SelectedTask.Duration);
                    }
                    else if (changedField == "Progress" && task.Work >= 0 && task.Duration >= 0)
                    {
                        task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value)* Timeworkaday, 2);
                    }
                    break;
            }

            StateHasChanged(); // Force UI update
        }

        private async Task ShowErrorMessage(string message)
        {
            await InvokeAsync(() => StateHasChanged());
            Console.WriteLine(message); // Replace with a UI notification if needed
        }



        private void OnTaskSelectedIdChanged(string selectedTaskId)
        {
            SelectedTaskId = selectedTaskId;
        }

        private void OnTaskSelected(Syncfusion.Blazor.DropDowns.ChangeEventArgs<string, TaskInfoModel> args)
        {
            if (args.ItemData != null)
            {
                // Check if an existing task is being edited
                var editingTask = TaskCollectionForAssignment.FirstOrDefault(t => t.Id == args.PreviousItemData?.Id);
                if (editingTask != null)
                {
                    // Update existing row
                    editingTask.Id = args.ItemData.Id;
                    editingTask.Name = args.ItemData.Name;
                }
                else
                {
                    // Handle a new row added via the "New" button
                    var newTask = new TaskInfoModel
                    {
                        Id = args.ItemData.Id,
                        Name = args.ItemData.Name
                    };
                    TaskCollectionForAssignment = TaskCollectionForAssignment.Append(newTask).ToList();

                }
                StateHasChanged();
            }
        }

        private void OnDurationChanged(double? newDuration)
        {
            SelectedTask.Duration = newDuration;
            // Recalculate end date based on duration
            if (newDuration < 1000000000)
            {
                if (SelectedTask.StartDate.HasValue && SelectedTask.Duration.HasValue)
                {
                    SelectedTask.EndDate = SelectedTask.StartDate.Value.AddDays(SelectedTask.Duration.Value - 1);
                }
                else
                {
                    var valueForTodaysDate = DateTime.Today;
                    SelectedTask.StartDate = valueForTodaysDate;
                    SelectedTask.EndDate = valueForTodaysDate;
                    SelectedTask.Duration = 1;
                }
                CalculateValuesFrom("Duration");
                StateHasChanged();
            }
            else
            {
                // SelectedTask.Duration = 1;
                // SelectedTask.Progress = (SelectedTask.Work /(SelectedTask.Duration*Timeworkaday)) * accumulatedtotalSelectedUnits;
                double work = SelectedTask.Work ?? 0;
                double duration = SelectedTask.Duration ?? 1; // avoid division by 0
                SelectedTask.Progress = (work / (duration * Timeworkaday)) * accumulatedtotalSelectedUnits;

            }

        }

        private void OnDateChanged(DateTime? newValue, bool isStartDate)
        {
            // Set default date if cleared
            var valueForTodaysDate = newValue ?? DateTime.Today;
            if (isStartDate)
            {
                SelectedTask.StartDate = valueForTodaysDate;
            }
            else
            {
                SelectedTask.EndDate = valueForTodaysDate;
            }
            // Validate: EndDate must be >= StartDate
            if (SelectedTask.StartDate.HasValue && SelectedTask.EndDate.HasValue && SelectedTask.StartDate > SelectedTask.EndDate)
            {
                ToastObj.ShowAsync(Toast[7]);
                SelectedTask.StartDate = valueForTodaysDate;
                SelectedTask.EndDate = valueForTodaysDate;
                SelectedTask.Duration = 1;
                var task = SelectedTask;
                task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value) * Timeworkaday, 2);
                StateHasChanged();
                return;
            }

            // Recalculate duration and work
            if (SelectedTask.StartDate.HasValue && SelectedTask.EndDate.HasValue)
            {
                SelectedTask.Duration = ((SelectedTask.EndDate.Value.Date - SelectedTask.StartDate.Value.Date).TotalDays) + 1;
                var task = SelectedTask;
                task.Work = Math.Round(((task.Progress) / accumulatedtotalSelectedUnits * task.Duration.Value) * Timeworkaday, 2);
            }
            else
            {
                SelectedTask.Duration = 0;
            }

            StateHasChanged();
        }

        // Method to check if the task is a parent
        private bool IsTaskParent(int taskId)
        {
            return TaskCollection.Any(task =>
                int.TryParse(task.ParentId, out var parentId) && parentId == taskId);
        }

        private void OnCheckboxChangedHandler(Microsoft.AspNetCore.Components.ChangeEventArgs e, int resourceId)
        {
            bool isChecked = e?.Value is bool b && b;
            OnCheckboxChanged(resourceId, isChecked);
        }


        private void OnCheckboxChanged(int resourceId, bool isChecked)
        {
            var existing = AssignmentCollection.FirstOrDefault(a => a.ResourceId == resourceId && a.TaskId == SelectedTask.Id);
            if (isChecked)
            {
                if (existing == null)
                {
                    AssignmentCollection.Add(new AssignmentModel
                    {
                        Id = tempId--, // ?? Assign unique temporary negative ID
                        ResourceId = resourceId,
                        TaskId = SelectedTask.Id ?? 0,
                        Unit = 0,
                        IsSelected = true
                    });
                }
                else
                {
                    existing.IsSelected = true;
                }
            }
            else
            {
                if (existing != null)
                {
                    existing.IsSelected = false;
                    AssignmentCollection.Remove(existing); // Remove it completely
                }
                // Also reset in ResourceAssignmentCollection (UI grid model)
                var resourceView = ResourceAssignmentCollection.FirstOrDefault(r => r.ResourceId == resourceId);
                if (resourceView != null)
                {
                    var originalresourceunits = resourceView.Unit;
                    accumulatedtotalSelectedUnits -= originalresourceunits;
                    resourceView.Unit = 0;
                    resourceView.IsSelected = false;
                }
            }
            ResourceAssignmentCollection = ResourceAssignmentCollection.ToList();
            OnProgressChanged(SelectedTask.Progress);
            StateHasChanged();
        }



        private async Task OnTaskSelectionChanged(Microsoft.AspNetCore.Components.ChangeEventArgs e)
        {
            var resources = (await resourceallocrepository.GetResourcesByTaskIdAsync(SelectedTaskId,SelectedTask.ProjectCode)).ToList();
            //var resources = (await resourceallocrepository.GetResourcesByTaskIdAsync(SelectedTaskId)).ToList();
            // Ensure no null resources are added
            SelectedTaskIdCollection = resources?.Where(r => r != null).ToList() ?? new List<AssignmentModel>();
        }

        // Removes sequences of letters followed by optional numbers or symbols (+ or -)
        private string RemoveNumbersAfterLettersAndSymbols(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty; // Handle null or empty inputs gracefully

            return System.Text.RegularExpressions.Regex.Replace(input, @"[a-zA-Z]+\d*|[+-]\d+", string.Empty);
        }

        // Removes digits, hyphens, and plus signs from the input
        private string RemoveNumbers(string input)
        {
            if (string.IsNullOrEmpty(input))
                return string.Empty; // Return an empty string for null or empty inputs

            return System.Text.RegularExpressions.Regex.Replace(input, @"[\d\-\+]+", string.Empty);
        }

        // Processes the string by extracting the part starting from '+' or '-' and removing '+'
        private string ProcessString(string input)
        {
            if (string.IsNullOrEmpty(input) || (!input.Contains('+') && !input.Contains('-')))
                return "0"; // Return "0" if no '+' or '-' is present

            // Extract everything from the first occurrence of '+' or '-' onward
            string result = System.Text.RegularExpressions.Regex.Replace(input, @".*?(?=[\+\-])", string.Empty);

            return result.Replace("+", string.Empty); // Remove '+' symbols
        }

        // Maps predecessor codes to meaningful descriptions
        private string MapPredecessor(string predecessor)
        {
            if (string.IsNullOrEmpty(predecessor))
                return "Unknown"; // Return a default value for null or empty inputs

            return predecessor switch
            {
                "FS" => "Finish-Start",
                "SS" => "Start-Start",
                "FF" => "Finish-Finish",
                "SF" => "Start-Finish",
                _ => predecessor // Default to the original value if no mapping is found
            };
        }



        public void TaskbarDragAndDrop()
        {
            taskbarUpdate = !taskbarUpdate;
            StateHasChanged();
        }

        public class TypeOptionModel
        {
            public string ValueField { get; set; }
            public string TextField { get; set; }
        }

        //protected override void OnInitialized()
        //{
        //    ProjectStart = publicClassInstance.GetProjectStart();
        //    ProjectEnd = publicClassInstance.GetProjectEnd();
        //    Timeworkaday=publicClassInstance.GetTimeworkaday();
        //    SelectedProjectcode=publicClassInstance.GetSelectedProjectcode();

        //    // Toolbaritems = new List<object>
        //    // {
        //    //     "CollapseAll",
        //    //     "ExpandAll",
        //    //     "Search"
        //    // };
        //}
        //private async Task LoadProjectContextAsync()
        //{
        //    var currentProject = await ProjectContextService.GetCurrentProjectAsync();
        //    var summary = await ProjectContextService.GetCurrentProjectSummaryAsync();

        //    //if (!currentProject.HasProject)
        //    //    throw new InvalidOperationException("Please select a project before opening resource allocation.");

        //    ProjectStart = summary.StartDate ?? DateTime.Today;
        //    ProjectEnd = summary.EndDate ?? DateTime.Today.AddMonths(1);
        //    Timeworkaday = 8.0;
        //    //SelectedProjectcode = currentProject.ProjectId;
        //    SelectedProjectcode = currentProject.IsAllProjects ? string.Empty : currentProject.ProjectId;
        //}
        private async Task LoadProjectContextAsync()
        {
            var currentProject = await ProjectContextService.GetCurrentProjectAsync();
            var summary = await ProjectContextService.GetCurrentProjectSummaryAsync();

            if (!currentProject.HasProject)
            {
                ProjectStart = DateTime.Today;
                ProjectEnd = DateTime.Today.AddMonths(1);
                Timeworkaday = 8.0;
                SelectedProjectcode = string.Empty;
                return;
            }

            ProjectStart = summary.StartDate ?? DateTime.Today;
            ProjectEnd = summary.EndDate ?? DateTime.Today.AddMonths(1);
            Timeworkaday = 8.0;
            SelectedProjectcode = currentProject.IsAllProjects
                ? string.Empty
                : currentProject.ProjectId;
        }
        public async Task OnRowSelected(RowSelectEventArgs<TaskInfoModel> args)
        {
            if (!_canManageResourceAllocation)
            {
                Toolbaritems.RemoveAll(t => t is ToolbarItem item && item.Id == "AllocateResource");

                if (args.Data is not null && args.Data.Id.HasValue)
                {
                    await SelectAllocationTaskForSidePanelAsync(args.Data);
                }

                await InvokeAsync(StateHasChanged);
                return;
            }

            if (args.RowIndex >= 0)
            {
                if (!Toolbaritems.OfType<ToolbarItem>().Any(t => t.Id == "AllocateResource"))
                {
                    Toolbaritems.Add(new ToolbarItem
                    {
                        Text = "Allocate",
                        TooltipText = "Allocate Resource",
                        Id = "AllocateResource",
                        PrefixIcon = "e-icons e-share"
                    });
                }

                //if (args.Data is not null && args.Data.Id.HasValue)
                //{
                //    await SelectAllocationTaskForSidePanelAsync(args.Data);
                //}
            }
            else
            {
                Toolbaritems.RemoveAll(t => t is ToolbarItem item && item.Id == "AllocateResource");
            }

            await InvokeAsync(StateHasChanged);
        }
        private async Task SelectAllocationTaskForSidePanelAsync(TaskInfoModel row)
        {
            if (row is null || !row.Id.HasValue)
                return;

            _selectedLifecycleTask = row;
            _isAllocationDrawerVisible = true;
            _activeDrawerTab = "allocations";

            await LoadAllocationLifecyclePanelAsync();
        }
        private void SetAllocationView(ViewType selectedViewType)
        {
            viewType = selectedViewType;
            Check = selectedViewType == ViewType.ResourceView;
            StateHasChanged();
        }
        private string AllocationGanttHeight => "560px";

        private int GetActiveAllocationFilterCount()
        {
            var count = 0;

            if (SelectedResourceFilterId.HasValue && SelectedResourceFilterId.Value > 0)
                count++;

            if (AllocationStartDate.HasValue || AllocationEndDate.HasValue)
                count++;

            if (!string.IsNullOrWhiteSpace(AllocationSearchText))
                count++;

            return count;
        }

        private int GetActiveAllocationCount()
        {
            return AssignmentCollection?.Count ?? 0;
        }

        private int GetAllocatedResourceCount()
        {
            return AssignmentCollection?
                .Where(x => x.ResourceId > 0)
                .Select(x => x.ResourceId)
                .Distinct()
                .Count() ?? 0;
        }

        private double GetTotalAllocatedUnits()
        {
            return AssignmentCollection?.Sum(x => x.Unit) ?? 0;
        }

        private double GetAllocationEfficiency()
        {
            if (AssignmentCollection is null || AssignmentCollection.Count == 0)
                return 0;

            if (ResourceCollection is null || ResourceCollection.Count == 0)
                return 0;

            var totalCapacity = ResourceCollection.Sum(x => x.MaxUnit);
            var totalAllocated = AssignmentCollection.Sum(x => x.Unit);

            if (totalCapacity <= 0)
                return 0;

            return Math.Min(100, (totalAllocated / totalCapacity) * 100);
        }

        private int GetOverAllocationCount()
        {
            if (AssignmentCollection is null || ResourceCollection is null)
                return 0;

            return ResourceCollection.Count(resource =>
            {
                var allocated = AssignmentCollection
                    .Where(x => x.ResourceId == resource.Id)
                    .Sum(x => x.Unit);

                return resource.MaxUnit > 0 && allocated > resource.MaxUnit;
            });
        }
        private string GetAllocationShellClass()
        {
            return _isAllocationDrawerVisible && _selectedLifecycleTask is not null
                ? "allocation-shell allocation-shell-with-details"
                : "allocation-shell allocation-shell-full";
        }
        private string GetAllocationViewButtonClass(ViewType targetView)
        {
            return viewType == targetView
                ? "allocation-view-btn active"
                : "allocation-view-btn";
        }
        public async Task ToolbarClickHandler(ClickEventArgs args)
        {
            //if (args.Item.Id == "AllocateResource")
            //{
            //    // Get the selected row data
            //    var selectedRow = (await Gantt.GetSelectedRecordsAsync()).FirstOrDefault();
            //    if (selectedRow != null)
            //    {
            //        // Ensure the selected row is a task and not a resource
            //        if (!TaskCollection.Any(task => task.Id == selectedRow.Id))
            //        {
            //            await this.ToastObj.ShowAsync(Toast[0]);
            //            return; // Stop execution if a resource is selected
            //        }
            //        SelectedTask = selectedRow;
            //        int selectedTaskId = SelectedTask.Id ?? 0; // Default to 0 if nul
            //                                                   // Fetch task name
            //        AllTaskNames = (await resourceallocrepository.GetTaskCollectionDynamicAsync())
            //        .Where(task => task.Id != selectedTaskId) // Exclude the selected task
            //        .Select(task => new TaskInfoModel
            //        {
            //            Id = task.Id,
            //            Name = task.Name
            //        })
            //        .ToList();

            //        var taskNameFinder = TaskCollection.Select(task => task.Name).ToList();
            //        // Fetch task details for the selected task ID
            //        TaskCollectionForAssignment = (await resourceallocrepository.GetTaskByIdAsync(selectedTaskId))
            //        .Where(task => task.Id.HasValue && task.Id.Value != 0) // Exclude null or 0 IDs
            //            .Select(task => new TaskInfoModel
            //            {
            //                Predecessoridfinder = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor
            //            })
            //            .ToList();

            //        if (TaskCollectionForAssignment != null && TaskCollectionForAssignment.Any())
            //        {
            //            var predecessorFinder = TaskCollectionForAssignment[0]?.Predecessoridfinder;
            //            if (!string.IsNullOrEmpty(predecessorFinder))
            //            {
            //                var predecessors = predecessorFinder.Split(',', StringSplitOptions.RemoveEmptyEntries);
            //                List<TaskInfoModel> taskList = new List<TaskInfoModel>();

            //                foreach (var predecessor in predecessors)
            //                {
            //                    int predecessorId = TryParseInt(RemoveNumbersAfterLettersAndSymbols(predecessor));
            //                    var tasks = (await resourceallocrepository.GetTaskByIdAsync(predecessorId))
            //                        .Where(task => task.Id.HasValue && task.Id.Value != 0) // Exclude null or 0 IDs
            //                        .Select(task => new TaskInfoModel
            //                        {
            //                            Id = task.Id,
            //                            Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
            //                            ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
            //                            OffSet = string.IsNullOrEmpty(predecessor) ? null : ProcessString(predecessor),
            //                            Predecessor = string.IsNullOrEmpty(predecessor) ? null : MapPredecessor(RemoveNumbers(predecessor))
            //                        });
            //                    taskList.AddRange(tasks);
            //                }
            //                TaskCollectionForAssignment = taskList;
            //            }
            //        }
            //        isDialogVisible = true; // Ensure overlay is visible
            //    }
            //    else
            //    {
            //        await this.ToastObj.ShowAsync(Toast[1]);
            //    }
            //    accumulatedtotalSelectedUnits = AssignmentCollection.Where(a => a.TaskId == SelectedTask.Id).Sum(a => a.Unit);
            //}
            if (args.Item.Id == "AllocateResource")
            {
                var selectedRow = (await Gantt.GetSelectedRecordsAsync()).FirstOrDefault();

                if (selectedRow is null)
                {
                    await ToastObj.ShowAsync(Toast[1]);
                    return;
                }

                if (!TaskCollection.Any(task => task.Id == selectedRow.Id))
                {
                    await ToastObj.ShowAsync(Toast[0]);
                    return;
                }

                await OpenAllocationFromRowAsync(selectedRow);
                return;
            }
            if (args.Item.Id == "ShowHideBar")
            {
                ShowOverallocation = ShowOverallocation ? false : true;
            }
        }


        private void OnRowSelecting(RowSelectingEventArgs<TaskInfoModel> args)
        {
            // Handle row selection
            SelectedTask = args.Data;
        }

        private void RefreshAvailableTasks()
        {
            // Recalculate assigned task IDs after deletion
            var assignedTaskIds = TaskCollectionForAssignment.Select(t => t.Id).ToList();

            // Refresh the dropdown by removing only currently assigned tasks
            AllTaskNames = AllTaskNames.Where(t => !assignedTaskIds.Contains(t.Id) || t.Id == EditingTaskId).ToList();
        }

        private void OnDeleteTask(TaskInfoModel task)
        {
            TaskCollectionForAssignment.Remove(task);
            RefreshAvailableTasks(); // Update dropdown to show deleted task again
        }


        private void OnActionBeginHandler(ActionEventArgs<TaskInfoModel> args)
        {
            if (args.RequestType == Syncfusion.Blazor.Grids.Action.BeginEdit)
            {
                EditingTaskId = args.Data.Id; // Capture the task being edited
                var assignedTaskIds = TaskCollectionForAssignment.Select(t => t.Id).ToList();
                AllTaskNames = AllTaskNames.Where(t => !assignedTaskIds.Contains(t.Id) || t.Id == EditingTaskId).ToList();
            }
            else if (args.RequestType == Syncfusion.Blazor.Grids.Action.Cancel)
            {
                var deletedTask = args.Data;
                OnDeleteTask(deletedTask);
            }
            if (args.RequestType == Syncfusion.Blazor.Grids.Action.Delete)
            {
                var deletedTask = args.Data;
                OnDeleteTask(deletedTask);
            }
        }


        private void ToolbarClickHandler2(Syncfusion.Blazor.Navigations.ClickEventArgs args)
        {
            if (args.Item.Text == "Edit" || args.Item.Text == "Delete" ||
                args.Item.Text == "Update" || args.Item.Text == "Cancel")
            {
                //Add a fuction
            }
            if (args.Item.Text == "Delete")
            {

            }
            if (args.Item.Text == "Add")
            {
                // Get assigned task IDs
                var assignedTaskIds = TaskCollectionForAssignment.Select(t => t.Id).ToList();
                // Filter out already assigned tasks
                AllTaskNames = AllTaskNames.Where(t => !assignedTaskIds.Contains(t.Id)).ToList();
            }
            StateHasChanged();
        }

        private string OnSaveResourcesAssignment()
        {
            CollectedResourcesAssignment.Clear();
            foreach (var resource in ResourceAssignmentCollection)
            {
                if ((resource.ResourceId>0) && !string.IsNullOrWhiteSpace(resource.ResourceName)&&(resource.Unit>0))
                {
                    CollectedResourcesAssignment.Add(new ResourceAssignmentViewModel
                    {
                        ResourceId = resource.ResourceId,
                        Unit = resource.Unit,
                        IsSelected = resource.IsSelected
                    });
                }
            }
            return "Resources assignment saved successfully.";
        }


        private List<int> ParsePredecessors(string predecessorStr)
        {
            if (string.IsNullOrWhiteSpace(predecessorStr)) return new();
            return predecessorStr.Split(',')
                .Select(p =>
                {
                    var digits = new string(p.TakeWhile(char.IsDigit).ToArray());
                    return int.TryParse(digits, out int id) ? id : -1;
                })
                .Where(id => id > 0)
                .ToList();
        }

        private bool ValidatePredecessorsBeforeSave(
            int currentTaskId,
            List<PredecessorModel> newDependencies,
            List<TaskInfoModel> allTasks)
        {
            var dependencyGraph = new Dictionary<int, List<int>>();
            foreach (var task in allTasks)
            {
                int taskId = TryParseInt(task.Id);
                dependencyGraph[taskId] = ParsePredecessors(task.Predecessor ?? "");
            }
            // Add new dependencies for the selected task
            if (!dependencyGraph.ContainsKey(currentTaskId))
                dependencyGraph[currentTaskId] = new List<int>();
            foreach (var dep in newDependencies)
            {
                if (int.TryParse(dep.TaskId, out int predId))
                {
                    if (predId == currentTaskId)
                        return false; // self-dependency
                    dependencyGraph[currentTaskId].Add(predId);
                }
            }
            // DFS for cycle detection
            var visited = new HashSet<int>();
            var recStack = new HashSet<int>();
            bool HasCycle(int node)
            {
                if (!visited.Contains(node))
                {
                    visited.Add(node);
                    recStack.Add(node);
                    if (dependencyGraph.TryGetValue(node, out var neighbors))
                    {
                        foreach (var neighbor in neighbors)
                        {
                            if (!visited.Contains(neighbor) && HasCycle(neighbor))
                                return true;
                            else if (recStack.Contains(neighbor))
                                return true;
                        }
                    }
                }
                recStack.Remove(node);
                return false;
            }
            return !HasCycle(currentTaskId);
        }


        private string OnSaveDependencies()
        {
            CollectedDependencies.Clear();
            foreach (var task in TaskCollectionForAssignment)
            {
                if (!string.IsNullOrWhiteSpace(task.Name) && !string.IsNullOrWhiteSpace(task.Predecessor))
                {
                    CollectedDependencies.Add(new PredecessorModel
                    {
                        TaskId = task.Id.ToString(),
                        TypeValue = task.Predecessor,
                        Offset = task.OffSetDisplayInt
                    });
                }
            }
            string finalPredecessorString = BuildPredecessorString(CollectedDependencies);
            return finalPredecessorString;
        }


        private string BuildPredecessorString(List<PredecessorModel> dependencies)
        {
            string MapToCode(string longType) => longType switch
            {
                "Finish-Start" => "FS",
                "Start-Start" => "SS",
                "Finish-Finish" => "FF",
                "Start-Finish" => "SF",
                _ => ""
            };

            if (dependencies == null || dependencies.Count == 0)
            {
                return string.Empty;
            }
            var result = string.Join(",", dependencies.Select(dep =>
            {
                string code = MapToCode(dep.TypeValue ?? "");
                string offset = dep.Offset > 0 ? $"+{dep.Offset}" :
                                dep.Offset < 0 ? $"{dep.Offset}" : "";
                return $"{dep.TaskId}{code}{offset}";
            }));
            return result;
        }

        private int ParseLag(string? lagStr)
        {
            return int.TryParse(lagStr, out int lag) ? lag : 0;
        }


        private bool ValidateTaskDatesAgainstDependencies(
        TaskInfoModel selectedTask,
        List<PredecessorModel> dependencies,
        List<TaskInfoModel> allTasks)
        {
            if (selectedTask == null || dependencies == null || allTasks == null)
                return false;
            DateTime selectedStart = (selectedTask.StartDate ?? DateTime.MinValue).Date;
            DateTime selectedEnd = (selectedTask.EndDate ?? DateTime.MinValue).Date;
            foreach (var dep in dependencies)
            {
                if (!int.TryParse(dep.TaskId, out int predId))
                    continue;
                var predecessor = allTasks.FirstOrDefault(t => TryParseInt(t.Id) == predId);
                if (predecessor == null)
                    continue;
                DateTime predStart = (predecessor.StartDate ?? DateTime.MinValue).Date;
                DateTime predEnd = (predecessor.EndDate ?? DateTime.MinValue).Date;
                int lag = ParseLag(dep.Offset.ToString() ?? "0");
                switch (dep.TypeValue)
                {
                    case "Finish-Start":
                        if ((selectedStart - predEnd.AddDays(1)).Days != lag)
                            return false;
                        break;
                    case "Start-Start":
                        if ((selectedStart - predStart).Days != lag)
                            return false;
                        break;
                    case "Finish-Finish":
                        if ((selectedEnd - predEnd).Days != lag)
                            return false;
                        break;
                    case "Start-Finish":
                        if ((predStart - selectedEnd.AddDays(1)).Days != lag)
                            return false;
                        break;

                    default:
                        return false;
                }
            }
            return true;
        }

        private bool HasCriticalDateChangeAffectingSuccessors(
        TaskInfoModel originalTask,
        TaskInfoModel updatedTask,
        List<TaskInfoModel> allTasks)
        {
            if (originalTask == null || updatedTask == null || allTasks == null)
                return false;

            int currentTaskId = TryParseInt(updatedTask.Id);

            DateTime originalStart = (originalTask.StartDate ?? DateTime.MinValue).Date;
            DateTime updatedStart = (updatedTask.StartDate ?? DateTime.MinValue).Date;
            bool isStartChanged = originalStart != updatedStart;

            DateTime originalEnd = (originalTask.EndDate ?? DateTime.MinValue).Date;
            DateTime updatedEnd = (updatedTask.EndDate ?? DateTime.MinValue).Date;
            bool isEndChanged = originalEnd != updatedEnd;

            if (!isStartChanged && !isEndChanged)
                return false; // No date change, no reason to check successors

            foreach (var task in allTasks)
            {
                var parsedPredecessors = ParsePredecessors(task.Predecessor ?? "");
                if (!parsedPredecessors.Contains(currentTaskId))
                    continue;

                // Find exact match in the raw string to get the type
                var rawPreds = (task.Predecessor ?? "").Split(',', StringSplitOptions.RemoveEmptyEntries);
                foreach (var predStr in rawPreds)
                {
                    var digits = new string(predStr.TakeWhile(char.IsDigit).ToArray());
                    if (!int.TryParse(digits, out int predId) || predId != currentTaskId)
                        continue;

                    // Extract dependency type code: FS, SS, FF, SF
                    string typeCode = predStr.Substring(digits.Length, 2).ToUpperInvariant();

                    // Decide if change is critical
                    if ((isEndChanged && (typeCode == "FS" || typeCode == "FF")) ||
                        (isStartChanged && (typeCode == "SS" || typeCode == "SF")))
                    {
                        return true; // Invalid change due to successor dependency
                    }
                }
            }

            return false; // Safe to save
        }


        //public async Task UpdateAncestorsAsync(string taskId)
        //{
        //    // Retrieve the parent task ID of the current task
        //    var parentId = await resourceallocrepository.GetParentId(taskId);
        //    // If there's no parent, we've reached the top of the hierarchy
        //    if (string.IsNullOrEmpty(parentId))
        //        return;
        //    // Update the current parent based on its children
        //    await UpdateParentTaskAsync(parentId);
        //    // Recurse upward to update all ancestors
        //    await UpdateAncestorsAsync(parentId);
        //}

        public async Task UpdateAncestorsAsync(string taskId, int? projectCode)
        {
            var parentId = await resourceallocrepository.GetParentId(taskId, projectCode);

            if (string.IsNullOrWhiteSpace(parentId))
                return;

            await UpdateParentTaskAsync(parentId, projectCode);

            await UpdateAncestorsAsync(parentId, projectCode);
        }
        public async Task UpdateParentTaskAsync(string parentTaskId, int? projectCode)
        {
            var childTasks = await resourceallocrepository.GetChildTasksFromDatabaseAsync(
                parentTaskId,
                projectCode);

            if (childTasks is null || !childTasks.Any())
                return;

            var minStartDate = childTasks.Min(t => t.StartDate ?? DateTime.MaxValue);
            var maxEndDate = childTasks.Max(t => t.EndDate ?? DateTime.MinValue);

            var totalDurationDateSpan = (maxEndDate - minStartDate).TotalDays + 1;
            var totalDuration = childTasks.Sum(t => t.Duration ?? 0);

            var weightedProgress = totalDuration == 0
                ? 0
                : childTasks
                    .Where(t => t.Duration != null)
                    .Sum(t => t.Progress * (t.Duration ?? 0)) / totalDuration;

            var updatedTask = new TaskInfoModel
            {
                ProjectCode = projectCode,
                Id = int.Parse(parentTaskId),
                Work = childTasks.Sum(t => t.Work ?? 0),
                Progress = Math.Floor(weightedProgress),
                StartDate = minStartDate,
                EndDate = maxEndDate,
                Duration = totalDurationDateSpan
            };

            await resourceallocrepository.UpdateTaskInDatabaseAsync(updatedTask);
        }        //public async Task UpdateParentTaskAsync(string parentTaskId)
        //{
        //    var childTasks = await resourceallocrepository.GetChildTasksFromDatabaseAsync(parentTaskId);
        //    if (childTasks == null || !childTasks.Any())
        //        return;
        //    // Dates must not be null
        //    DateTime minStartDate = childTasks.Min(t => t.StartDate ?? DateTime.MaxValue);
        //    DateTime maxEndDate = childTasks.Max(t => t.EndDate ?? DateTime.MinValue);
        //    // Calculate total duration based on date span
        //    double totalDurationdatespan = (maxEndDate - minStartDate).TotalDays + 1;
        //    // Calculate total duration without basing on date span
        //    double totalDuration = childTasks.Sum(t => t.Duration ?? 0);
        //    // Weighted progress based on actual duration between StartDate and EndDate
        //    double weightedProgress = totalDuration == 0 ? 0 : childTasks.Where(t => t.Duration != null).Sum(t => (t.Progress) * (t.Duration ?? 0)) / totalDuration; //Used by syncfusion gannt
        //    int finalProgress = (int)Math.Floor(weightedProgress);
        //    double totalWork = childTasks.Sum(t => t.Work ?? 0);
        //    var updatedTask = new TaskInfoModel
        //    {
        //        Id = int.Parse(parentTaskId),
        //        Work = totalWork,
        //        Progress = finalProgress,
        //        StartDate = minStartDate,
        //        EndDate = maxEndDate,
        //        Duration = totalDurationdatespan
        //    };
        //    await resourceallocrepository.UpdateTaskInDatabaseAsync(updatedTask);
        //}

        //private async Task RecalculateTaskDatesAndDurationAsync(int? taskId)
        //{
        //    if (taskId == null) return;

        //    // 1. Update successors (downwards)
        //    await RecalculateSuccessorsAsync(taskId.Value);

        //    // 2. Update parent chain (upwards)
        //    await RecalculateParentDatesAndDurationAsync(taskId.Value);
        //}
        private async Task RecalculateTaskDatesAndDurationAsync(int? taskId, int? projectCode)
        {
            if (taskId is null)
                return;

            await RecalculateSuccessorsAsync(taskId.Value, projectCode);

            await RecalculateParentDatesAndDurationAsync(taskId.Value, projectCode);
        }
        //private async Task RecalculateSuccessorsAsync(int? taskId)
        //{
        //    var successors = await resourceallocrepository.GetSuccessorTasksAsync(taskId.ToString(), SelectedProjectcode);

        //    foreach (var successor in successors)
        //    {
        //        // Get dependency details
        //        var dependency = await resourceallocrepository.GetDependencyAsync(successor.Id, taskId.ToString());

        //        if (dependency == null)
        //            continue;

        //        var (dependencyType, lag) = dependency.Value;

        //        // Get the actual task (single item)
        //        var currentTask = (await resourceallocrepository.GetTaskByIdAsync(taskId))
        //                          .FirstOrDefault();

        //        if (currentTask == null)
        //            continue;

        //        switch (dependencyType)
        //        {
        //            case "Finish-Start":
        //                successor.StartDate = currentTask.EndDate?.AddDays(lag);
        //                break;

        //            case "Start-Start":
        //                successor.StartDate = currentTask.StartDate?.AddDays(lag);
        //                break;

        //            case "Finish-Finish":
        //                successor.EndDate = currentTask.EndDate?.AddDays(lag);
        //                break;

        //            case "Start-Finish":
        //                successor.EndDate = currentTask.StartDate?.AddDays(lag);
        //                break;
        //        }

        //        // Recalculate duration
        //        if (successor.StartDate != null && successor.EndDate != null)
        //        {
        //            successor.Duration = (int)(successor.EndDate.Value - successor.StartDate.Value).TotalDays;
        //        }

        //        await resourceallocrepository.UpdateTaskDatesAsync(successor);

        //        // Recurse to successors of this successor
        //        await RecalculateSuccessorsAsync(successor.Id);
        //    }
        //}
        private async Task RecalculateSuccessorsAsync(int taskId, int? projectCode)
        {
            var successors = await resourceallocrepository.GetSuccessorTasksAsync(
                taskId.ToString(),
                projectCode);

            foreach (var successor in successors)
            {
                var dependency = await resourceallocrepository.GetDependencyAsync(
                    successor.Id,
                    taskId.ToString(),
                    projectCode);

                if (dependency is null)
                    continue;

                var (dependencyType, lag) = dependency.Value;

                var currentTask = await resourceallocrepository.GetTaskByIdAsync(
                    taskId,
                    projectCode);

                if (currentTask is null)
                    continue;

                switch (dependencyType)
                {
                    case "Finish-Start":
                    case "FS":
                        successor.StartDate = currentTask.EndDate?.AddDays(lag);
                        break;

                    case "Start-Start":
                    case "SS":
                        successor.StartDate = currentTask.StartDate?.AddDays(lag);
                        break;

                    case "Finish-Finish":
                    case "FF":
                        successor.EndDate = currentTask.EndDate?.AddDays(lag);
                        break;

                    case "Start-Finish":
                    case "SF":
                        successor.EndDate = currentTask.StartDate?.AddDays(lag);
                        break;
                }

                if (successor.StartDate.HasValue && successor.EndDate.HasValue)
                {
                    successor.Duration =
                        (successor.EndDate.Value.Date - successor.StartDate.Value.Date).TotalDays + 1;
                }

                successor.ProjectCode = projectCode;

                await resourceallocrepository.UpdateTaskDatesAsync(successor);

                await RecalculateSuccessorsAsync(successor.Id ?? 0, projectCode);
            }
        }
        private void OnAllocationSearchInput(InputEventArgs args)
        {
            AllocationSearchText = args?.Value?.ToString() ?? string.Empty;
            ApplyAllocationFilters();
        }

        //private async Task RecalculateParentDatesAndDurationAsync(int? taskId)
        //{
        //    // Get the parent task of the current task
        //    var parentTask = await resourceallocrepository.GetParentTaskAsync(taskId);

        //    if (parentTask == null)
        //        return;

        //    // Get all children of the parent
        //    var childTasks = (await resourceallocrepository.GetChildTasksAsync(parentTask.Id))
        //                     .Where(c => c.StartDate != null && c.EndDate != null) // only valid children
        //                     .ToList();

        //    if (!childTasks.Any())
        //        return;

        //    // Recalculate parent's start and end date based on its children
        //    parentTask.StartDate = childTasks.Min(c => c.StartDate);
        //    parentTask.EndDate   = childTasks.Max(c => c.EndDate);

        //    // Update parent's duration
        //    if (parentTask.StartDate.HasValue && parentTask.EndDate.HasValue)
        //    {
        //        parentTask.Duration = (int)(parentTask.EndDate.Value - parentTask.StartDate.Value).TotalDays;
        //    }

        //    // Save updates
        //    await resourceallocrepository.UpdateTaskDatesAsync(parentTask);

        //    // Recurse further upwards to grandparents
        //    await RecalculateParentDatesAndDurationAsync(parentTask.Id);
        //}


        private async Task RecalculateParentDatesAndDurationAsync(int? taskId, int? projectCode)
        {
            var parentTask = await resourceallocrepository.GetParentTaskAsync(taskId, projectCode);

            if (parentTask is null)
                return;

            var childTasks = (await resourceallocrepository.GetChildTasksAsync(parentTask.Id, projectCode))
                .Where(c => c.StartDate != null && c.EndDate != null)
                .ToList();

            if (!childTasks.Any())
                return;

            parentTask.ProjectCode = projectCode;
            parentTask.StartDate = childTasks.Min(c => c.StartDate);
            parentTask.EndDate = childTasks.Max(c => c.EndDate);

            if (parentTask.StartDate.HasValue && parentTask.EndDate.HasValue)
            {
                parentTask.Duration =
                    (parentTask.EndDate.Value.Date - parentTask.StartDate.Value.Date).TotalDays + 1;
            }

            await resourceallocrepository.UpdateTaskDatesAsync(parentTask);

            await RecalculateParentDatesAndDurationAsync(parentTask.Id, projectCode);
        }


        private async Task OnDialogSave()
        {
            if ((ResourceAssignmentCollection.Any(r => r.Unit > 0)) || (SelectedTask != null && IsTaskParent(SelectedTask.Id ?? 0)))
            {
                if (string.IsNullOrWhiteSpace(SelectedTask.Name) || SelectedTask.StartDate == null || SelectedTask.EndDate == null)
                {
                    await ToastObj.ShowAsync(Toast[0]);
                    return;
                }
                // Collect and prepare new dependencies
                string finalPredecessorString = OnSaveDependencies(); // this fills CollectedDependencies
                var allTasks = await resourceallocrepository.GetTaskCollectionDynamicAsync();
                var allTaskModels = allTasks.Select(task => new TaskInfoModel
                {
                    ProjectCode = task.ProjectCode,
                    Id = TryParseInt(task.Id),
                    Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
                    StartDate = TryParseDateTime(task.StartDate),
                    EndDate = TryParseDateTime(task.EndDate),
                    Work = TryParseDouble(task.Work) ?? 0,
                    Duration = TryParseDouble(task.Duration) ?? 0,
                    Progress = TryParseInt(task.Progress),
                    ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
                    TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
                    Predecessor = task.Predecessor,
                    Cost = task.Cost,
                    AdditionalCost = task.AdditionalCost
                }).ToList();
                bool isValid = ValidatePredecessorsBeforeSave(SelectedTask.Id ?? 0, CollectedDependencies, allTaskModels);
                if (!isValid)
                {
                    await ToastObj.ShowAsync(Toast[10]); //Show validation failure on depenndencies
                    return;
                }
                bool isDateValid = ValidateTaskDatesAgainstDependencies(SelectedTask, CollectedDependencies, allTaskModels);
                if (!isDateValid)
                {
                    await ToastObj.ShowAsync(Toast[11]);
                    return;
                }
                var originalTask = allTaskModels.FirstOrDefault(t => t.Id == (SelectedTask.Id ?? 0));
                if (HasCriticalDateChangeAffectingSuccessors(originalTask, SelectedTask, allTaskModels))
                {
                    await ToastObj.ShowAsync(Toast[12]);
                    return;
                }
                SelectedTask.Predecessor = finalPredecessorString;
                await resourceallocrepository.TaskAllocationAsync(SelectedTask);
                //await RecalculateTaskDatesAndDurationAsync(SelectedTask.Id ?? 0);
                await RecalculateTaskDatesAndDurationAsync(SelectedTask.Id ?? 0,SelectedTask.ProjectCode);
                var tasks = await resourceallocrepository.GetTaskCollectionDynamicAsync();
                //await UpdateAncestorsAsync((SelectedTask.Id ?? 0).ToString());
                await UpdateAncestorsAsync((SelectedTask.Id ?? 0).ToString(),SelectedTask.ProjectCode);
                TaskCollection = (await resourceallocrepository.GetTaskCollectionDynamicAsync())
                    .Select(task => new TaskInfoModel
                    {
                        ProjectCode = task.ProjectCode,
                        Id = TryParseInt(task.Id),
                        Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
                        StartDate = TryParseDateTime(task.StartDate),
                        EndDate = TryParseDateTime(task.EndDate),
                        Work = TryParseDouble(task.Work),
                        Duration = TryParseDouble(task.Duration),
                        Progress = TryParseInt(task.Progress),
                        ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
                        TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
                        Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
                        Cost = task.Cost,
                        AdditionalCost = task.AdditionalCost
                    })
                    .ToList();
                //await resourceallocrepository.DeleteAssignmentAsync(SelectedTask.Id);
                await resourceallocrepository.DeleteAssignmentAsync(SelectedTask.Id,SelectedTask.ProjectCode);
                OnSaveResourcesAssignment();
                await resourceallocrepository.SaveAssignamentsAsync(CollectedResourcesAssignment,SelectedTask.Id,SelectedTask.ProjectCode);
                //await resourceallocrepository.SaveAssignamentsAsync(CollectedResourcesAssignment, SelectedTask.Id);
                await OnInitializedAsync();
                await ToastObj.ShowAsync(Toast[2]);
                isDialogVisible = false;
                StateHasChanged();
            }
            else
            {
                await OnInitializedAsync();
                await ToastObj.ShowAsync(Toast[9]);
            }
        }

        private void OnDialogCancel()
        {
            // Re-fetch the updated project list and update the grid's DataSource
            isDialogVisible = false;  // Hide the dialog without saving changes
            OnInitializedAsync();
            StateHasChanged();
        }

        private void OnDialogClose()
        {
            isDialogVisible = false;  // Ensure overlay is hidden when "X" is clicked
            StateHasChanged(); // Ensure re-render
        }
        private void OnDialogOpen()
        {
            _allocationWorkspaceTabIndex = 0;
            AllocationDialogResourceSearchText = string.Empty;

            TaskCollectionForAssignment = TaskCollectionForAssignment
                .Where(t => !string.IsNullOrEmpty(t.Name) && t.Id != 0)
                .ToList();

            ResourceAssignmentCollection = ResourceCollection.Select(resource =>
            {
                var match = AssignmentCollection
                    .FirstOrDefault(a =>
                        a.ResourceId == resource.Id &&
                        a.TaskId == SelectedTask.Id);

                return new ResourceAssignmentViewModel
                {
                    ResourceId = resource.Id,
                    ResourceName = resource.Name,
                    Role = resource.Group,
                    Unit = match?.Unit ?? 0,
                    IsSelected = match is not null && (match.IsSelected || match.Unit > 0)
                };
            }).ToList();

            RecalculateSelectedAllocationUnits();

            StateHasChanged();
        }
        private async Task<string?> ResolveAllocationProjectScopeAsync()
        {
            if (!string.IsNullOrWhiteSpace(SelectedProjectcode))
                return SelectedProjectcode;

            if (_currentResourceId is null || _currentResourceId.Value <= 0)
                return null;

            return await resourceallocrepository.GetAssignedProjectCodeForResourceAsync(
                _currentResourceId.Value);
        }
        private async Task LoadGanttDataAsync()
        {
            if (_canManageResourceAllocation)
            {
                var projectCode = await ResolveAllocationProjectScopeAsync();

                if (string.IsNullOrWhiteSpace(projectCode))
                {
                    ResourceCollection.Clear();
                    AssignmentCollection.Clear();
                    ResourceAssignmentCollection.Clear();
                    TaskCollection.Clear();
                    FilteredTaskCollection.Clear();

                    await InvokeAsync(StateHasChanged);
                    return;
                }

                ResourceCollection = (await resourceallocrepository.GetResourcesByProjectCodeAsync(projectCode)).ToList();
                AssignmentCollection = (await resourceallocrepository.GetAssignmentsByProjectCodeAsync(projectCode)).ToList();

                var rawTasks = await resourceallocrepository.GetTasksByProjectCodeAsync(projectCode);

                TaskCollection = rawTasks
                    .Select(task => new TaskInfoModel
                    {
                        ProjectCode = task.ProjectCode,
                        Id = TryParseInt(task.Id),
                        Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
                        Status = string.IsNullOrEmpty(task.Status) ? null : task.Status,
                        StartDate = TryParseDateTime(task.StartDate),
                        EndDate = TryParseDateTime(task.EndDate),
                        Work = TryParseDouble(task.Work) is double work ? Math.Round(work, 2) : (double?)null,
                        Duration = TryParseDouble(task.Duration) is double duration ? Math.Round(duration, 2) : (double?)null,
                        Progress = TryParseDouble(task.Progress) is double progress ? Math.Round(progress, 2) : 0,
                        ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
                        TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
                        Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
                        Cost = task.Cost,
                        AdditionalCost = task.AdditionalCost
                    })
                    .ToList();

                ApplyAllocationFilters();
                await InvokeAsync(StateHasChanged);
                return;
            }

            if (_currentResourceId is null || _currentResourceId.Value <= 0)
            {
                ResourceCollection.Clear();
                AssignmentCollection.Clear();
                ResourceAssignmentCollection.Clear();
                TaskCollection.Clear();
                FilteredTaskCollection.Clear();

                await InvokeAsync(StateHasChanged);
                return;
            }

            ResourceCollection = (await resourceallocrepository.GetResourceByResourceIdAsync(
                _currentResourceId.Value)).ToList();

            AssignmentCollection = (await resourceallocrepository.GetAssignmentsForResourceAsync(
                _currentResourceId.Value)).ToList();

            var assignedTasks = await resourceallocrepository.GetTaskCollectionForResourceAsync(
                _currentResourceId.Value);

            TaskCollection = assignedTasks
                .Select(task => new TaskInfoModel
                {
                    ProjectCode = task.ProjectCode,
                    Id = TryParseInt(task.Id),
                    Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
                    StartDate = TryParseDateTime(task.StartDate),
                    EndDate = TryParseDateTime(task.EndDate),
                    Work = TryParseDouble(task.Work) is double work ? Math.Round(work, 2) : (double?)null,
                    Duration = TryParseDouble(task.Duration) is double duration ? Math.Round(duration, 2) : (double?)null,
                    Progress = TryParseDouble(task.Progress) is double progress ? Math.Round(progress, 2) : 0,
                    ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
                    TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
                    Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
                    Cost = task.Cost,
                    AdditionalCost = task.AdditionalCost
                })
                .ToList();

            SelectedResourceFilterId = _currentResourceId.Value;

            ApplyAllocationFilters();
            await InvokeAsync(StateHasChanged);
        }
        private static string GetTaskStatusDisplay(TaskInfoModel? task)
        {
            if (task is null)
                return "Unknown";

            if (!string.IsNullOrWhiteSpace(task.Status))
                return task.Status.Trim();

            if (task.Progress >= 100)
                return "Completed";

            if (task.Progress > 0)
                return "In Progress";

            return "Not Started";
        }
        //private async Task LoadGanttDataAsync()
        //{
        //    if (_canManageResourceAllocation)
        //    {
        //        var projectCode = await ResolveAllocationProjectScopeAsync();

        //        if (string.IsNullOrWhiteSpace(projectCode))
        //        {
        //            ResourceCollection.Clear();
        //            AssignmentCollection.Clear();
        //            ResourceAssignmentCollection.Clear();
        //            TaskCollection.Clear();
        //            FilteredTaskCollection.Clear();

        //            await InvokeAsync(StateHasChanged);
        //            return;
        //        }

        //        ResourceCollection = (await resourceallocrepository.GetResourcesByProjectCodeAsync(projectCode)).ToList();
        //        AssignmentCollection = (await resourceallocrepository.GetAssignmentsByProjectCodeAsync(projectCode)).ToList();

        //        var rawTasks = await resourceallocrepository.GetTasksByProjectCodeAsync(projectCode);

        //        TaskCollection = rawTasks
        //            .Select(task => new TaskInfoModel
        //            {
        //                ProjectCode = task.ProjectCode,
        //                Id = TryParseInt(task.Id),
        //                Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
        //                StartDate = TryParseDateTime(task.StartDate),
        //                EndDate = TryParseDateTime(task.EndDate),
        //                Work = TryParseDouble(task.Work) is double work ? Math.Round(work, 2) : (double?)null,
        //                Duration = TryParseDouble(task.Duration) is double duration ? Math.Round(duration, 2) : (double?)null,
        //                Progress = TryParseDouble(task.Progress) is double progress ? Math.Round(progress, 2) : 0,
        //                ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
        //                TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
        //                Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
        //                Cost = task.Cost,
        //                AdditionalCost = task.AdditionalCost
        //            })
        //            .ToList();

        //        ApplyAllocationFilters();
        //        await InvokeAsync(StateHasChanged);
        //        return;
        //    }
        //    {
        //        ResourceCollection = (await resourceallocrepository.GetAllResourcesAsync()).ToList();
        //        AssignmentCollection = (await resourceallocrepository.GetAllAssignmentsAsync()).ToList();

        //        var rawTasks = await resourceallocrepository.GetTaskCollectionDynamicAsync();

        //        TaskCollection = rawTasks
        //            .Select(task => new TaskInfoModel
        //            {
        //                ProjectCode = task.ProjectCode,
        //                Id = TryParseInt(task.Id),
        //                Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
        //                StartDate = TryParseDateTime(task.StartDate),
        //                EndDate = TryParseDateTime(task.EndDate),
        //                Work = TryParseDouble(task.Work) is double work ? Math.Round(work, 2) : (double?)null,
        //                Duration = TryParseDouble(task.Duration) is double duration ? Math.Round(duration, 2) : (double?)null,
        //                Progress = TryParseDouble(task.Progress) is double progress ? Math.Round(progress, 2) : 0,
        //                ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
        //                TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
        //                Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
        //                Cost = task.Cost,
        //                AdditionalCost = task.AdditionalCost
        //            })
        //            .ToList();

        //        ApplyAllocationFilters();
        //        await InvokeAsync(StateHasChanged);
        //        return;
        //    }

        //    if (_currentResourceId is null || _currentResourceId.Value <= 0)
        //    {
        //        ResourceCollection.Clear();
        //        AssignmentCollection.Clear();
        //        ResourceAssignmentCollection.Clear();
        //        TaskCollection.Clear();
        //        FilteredTaskCollection.Clear();

        //        await InvokeAsync(StateHasChanged);
        //        return;
        //    }

        //    ResourceCollection = (await resourceallocrepository.GetResourceByResourceIdAsync(
        //        _currentResourceId.Value)).ToList();

        //    AssignmentCollection = (await resourceallocrepository.GetAssignmentsForResourceAsync(
        //        _currentResourceId.Value)).ToList();

        //    var assignedTasks = await resourceallocrepository.GetTaskCollectionForResourceAsync(
        //        _currentResourceId.Value);

        //    TaskCollection = assignedTasks
        //        .Select(task => new TaskInfoModel
        //        {
        //            ProjectCode = task.ProjectCode,
        //            Id = TryParseInt(task.Id),
        //            Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
        //            StartDate = TryParseDateTime(task.StartDate),
        //            EndDate = TryParseDateTime(task.EndDate),
        //            Work = TryParseDouble(task.Work) is double work ? Math.Round(work, 2) : (double?)null,
        //            Duration = TryParseDouble(task.Duration) is double duration ? Math.Round(duration, 2) : (double?)null,
        //            Progress = TryParseDouble(task.Progress) is double progress ? Math.Round(progress, 2) : 0,
        //            ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
        //            TaskType = string.IsNullOrEmpty(task.TaskType) ? null : task.TaskType,
        //            Predecessor = string.IsNullOrEmpty(task.Predecessor) ? null : task.Predecessor,
        //            Cost = task.Cost,
        //            AdditionalCost = task.AdditionalCost
        //        })
        //        .ToList();

        //    SelectedResourceFilterId = _currentResourceId.Value;

        //    ApplyAllocationFilters();
        //    await InvokeAsync(StateHasChanged);
        //}

        protected override async Task OnInitializedAsync()
        {
            await LoadAccessModeAsync();
            await LoadProjectContextAsync();
            await LoadGanttDataAsync();
        }

        public void ResourceTaskToogle()
        {
            if (viewType == ViewType.ResourceView)
            {
                viewType = ViewType.ProjectView;
            }
            else
            {
                viewType = ViewType.ResourceView;
            }
            StateHasChanged();
        }
        private async Task OnResourceFilterChangedAsync(Syncfusion.Blazor.DropDowns.ChangeEventArgs<int?, ResourceInfoModel> args)
        {
            SelectedResourceFilterId = args.Value;
            ApplyAllocationFilters();
            await InvokeAsync(StateHasChanged);
        }

        private async Task OnAllocationDateRangeChangedAsync(RangePickerEventArgs<DateTime?> args)
        {
            AllocationStartDate = args.StartDate;
            AllocationEndDate = args.EndDate;

            ApplyAllocationFilters();
            await InvokeAsync(StateHasChanged);
        }

        private void SetAllocationTimelineFromVisibleTasks()
        {
            var datedTasks = FilteredTaskCollection
                .Where(x => x.StartDate.HasValue || x.EndDate.HasValue)
                .Select(x => new
                {
                    Start = (x.StartDate ?? x.EndDate)!.Value.Date,
                    End = (x.EndDate ?? x.StartDate)!.Value.Date
                })
                .ToList();

            if (!datedTasks.Any())
                return;

            var minStart = datedTasks.Min(x => x.Start);
            var maxEnd = datedTasks.Max(x => x.End);

            if (maxEnd < minStart)
                maxEnd = minStart;

            ProjectStart = minStart.AddDays(-7);
            ProjectEnd = maxEnd.AddDays(14);
        }

        private void ApplyAllocationFilters()
        {
            IEnumerable<TaskInfoModel> filtered = TaskCollection;

            if (SelectedResourceFilterId.HasValue && SelectedResourceFilterId.Value > 0)
            {
                var assignedTaskIds = AssignmentCollection
                    .Where(x => x.ResourceId == SelectedResourceFilterId.Value)
                    .Select(x => x.TaskId)
                    .Distinct()
                    .ToHashSet();

                filtered = filtered.Where(x => x.Id.HasValue && assignedTaskIds.Contains(x.Id.Value));
            }

            if (AllocationStartDate.HasValue && AllocationEndDate.HasValue)
            {
                var start = AllocationStartDate.Value.Date;
                var end = AllocationEndDate.Value.Date;

                filtered = filtered.Where(x =>
                    x.StartDate.HasValue &&
                    x.EndDate.HasValue &&
                    x.StartDate.Value.Date <= end &&
                    x.EndDate.Value.Date >= start);
            }

            if (!string.IsNullOrWhiteSpace(AllocationSearchText))
            {
                var term = AllocationSearchText.Trim();

                filtered = filtered.Where(x =>
                    (!string.IsNullOrWhiteSpace(x.Name) &&
                     x.Name.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                    (x.Id.HasValue &&
                     x.Id.Value.ToString().Contains(term, StringComparison.OrdinalIgnoreCase)));
            }

            FilteredTaskCollection = filtered.ToList();

            SetAllocationTimelineFromVisibleTasks();
        }
        private readonly List<string> DependencyToolbarItems =
        [
            "Add",
            "Edit",
            "Delete",
            "Update",
            "Cancel",
            "Search"
        ];
        //private async Task OpenAllocationFromRowAsync(TaskInfoModel selectedRow)
        //{
        //    if (selectedRow is null)
        //        return;

        //    SelectedTask = selectedRow;
        //    int selectedTaskId = SelectedTask.Id ?? 0;

        //    AllTaskNames = (await resourceallocrepository.GetTaskCollectionDynamicAsync())
        //        .Where(task => task.Id != selectedTaskId)
        //        .Select(task => new TaskInfoModel
        //        {
        //            Id = task.Id,
        //            Name = task.Name
        //        })
        //        .ToList();

        //    TaskCollectionForAssignment = (await resourceallocrepository.GetTaskByIdAsync(selectedTaskId))
        //        .Where(task => task.Id.HasValue && task.Id.Value != 0)
        //        .Select(task => new TaskInfoModel
        //        {
        //            Predecessoridfinder = string.IsNullOrEmpty(task.Predecessor)
        //                ? null
        //                : task.Predecessor
        //        })
        //        .ToList();

        //    if (TaskCollectionForAssignment.Any())
        //    {
        //        var predecessorFinder = TaskCollectionForAssignment[0]?.Predecessoridfinder;

        //        if (!string.IsNullOrEmpty(predecessorFinder))
        //        {
        //            var predecessors = predecessorFinder.Split(',', StringSplitOptions.RemoveEmptyEntries);
        //            var taskList = new List<TaskInfoModel>();

        //            foreach (var predecessor in predecessors)
        //            {
        //                int predecessorId = TryParseInt(RemoveNumbersAfterLettersAndSymbols(predecessor));

        //                var tasks = (await resourceallocrepository.GetTaskByIdAsync(predecessorId))
        //                    .Where(task => task.Id.HasValue && task.Id.Value != 0)
        //                    .Select(task => new TaskInfoModel
        //                    {
        //                        Id = task.Id,
        //                        Name = string.IsNullOrEmpty(task.Name) ? null : task.Name,
        //                        ParentId = string.IsNullOrEmpty(task.ParentId) ? null : task.ParentId,
        //                        OffSet = string.IsNullOrEmpty(predecessor) ? null : ProcessString(predecessor),
        //                        Predecessor = string.IsNullOrEmpty(predecessor) ? null : MapPredecessor(RemoveNumbers(predecessor))
        //                    });

        //                taskList.AddRange(tasks);
        //            }

        //            TaskCollectionForAssignment = taskList;
        //        }
        //    }

        //    accumulatedtotalSelectedUnits = AssignmentCollection
        //        .Where(a => a.TaskId == SelectedTask.Id)
        //        .Sum(a => a.Unit);

        //    isDialogVisible = true;
        //    await InvokeAsync(StateHasChanged);
        //}
        private async Task OpenAllocationFromRowAsync(TaskInfoModel selectedRow)
        {
            if (!_canManageResourceAllocation)
            {
                await ToastObj.ShowAsync(new ToastModel
                {
                    Title = "Access Restricted",
                    Content = "You can view your allocation, but you do not have rights to allocate resources.",
                    CssClass = "e-toast-warning",
                    Icon = "e-warning toast-icons"
                });

                return;
            }
            if (selectedRow is null)
                return;

            if (!selectedRow.Id.HasValue || selectedRow.Id.Value <= 0)
            {
                await ToastObj.ShowAsync(new ToastModel
                {
                    Title = "Invalid Task",
                    Content = "The selected row is not a valid task.",
                    CssClass = "e-toast-warning",
                    Icon = "e-warning toast-icons"
                });

                return;
            }

            try
            {
                var selectedTaskId = selectedRow.Id.Value;
                var selectedProjectCode = selectedRow.ProjectCode;

                var taskFromDatabase = await resourceallocrepository.GetTaskByIdAsync(
                    selectedTaskId,
                    selectedProjectCode);

                if (taskFromDatabase is null)
                {
                    await ToastObj.ShowAsync(new ToastModel
                    {
                        Title = "Task Not Found",
                        Content = "The selected task could not be found under its project.",
                        CssClass = "e-toast-warning",
                        Icon = "e-warning toast-icons"
                    });

                    return;
                }

                SelectedTask = taskFromDatabase;

                AllTaskNames = (await resourceallocrepository.GetTaskCollectionDynamicAsync())
                    .Where(task =>
                        task.Id != selectedTaskId &&
                        task.ProjectCode == SelectedTask.ProjectCode)
                    .Select(task => new TaskInfoModel
                    {
                        ProjectCode = task.ProjectCode,
                        Id = task.Id,
                        Name = task.Name
                    })
                    .ToList();

                TaskCollectionForAssignment = new List<TaskInfoModel>();

                if (!string.IsNullOrWhiteSpace(SelectedTask.Predecessor))
                {
                    var predecessors = SelectedTask.Predecessor.Split(
                        ',',
                        StringSplitOptions.RemoveEmptyEntries);

                    foreach (var predecessor in predecessors)
                    {
                        var predecessorId = TryParseInt(
                            RemoveNumbersAfterLettersAndSymbols(predecessor));

                        var predecessorTask = await resourceallocrepository.GetTaskByIdAsync(
                            predecessorId,
                            SelectedTask.ProjectCode);

                        if (predecessorTask is null ||
                            !predecessorTask.Id.HasValue ||
                            predecessorTask.Id.Value == 0)
                        {
                            continue;
                        }

                        TaskCollectionForAssignment.Add(new TaskInfoModel
                        {
                            ProjectCode = predecessorTask.ProjectCode,
                            Id = predecessorTask.Id,
                            Name = string.IsNullOrEmpty(predecessorTask.Name)
                                ? null
                                : predecessorTask.Name,
                            ParentId = string.IsNullOrEmpty(predecessorTask.ParentId)
                                ? null
                                : predecessorTask.ParentId,
                            OffSet = string.IsNullOrEmpty(predecessor)
                                ? null
                                : ProcessString(predecessor),
                            Predecessor = string.IsNullOrEmpty(predecessor)
                                ? null
                                : MapPredecessor(RemoveNumbers(predecessor))
                        });
                    }
                }

                SelectedTaskId = selectedTaskId.ToString();

                var existingAssignments = await resourceallocrepository.GetResourcesByTaskIdAsync(
                    SelectedTaskId,
                    SelectedTask.ProjectCode);

                SelectedTaskIdCollection = existingAssignments
                    .Where(x => x is not null)
                    .ToList();

                accumulatedtotalSelectedUnits = AssignmentCollection
                    .Where(a => a.TaskId == SelectedTask.Id)
                    .Sum(a => a.Unit);

                isDialogVisible = true;
            }
            catch (InvalidOperationException ex)
            {
                await ToastObj.ShowAsync(new ToastModel
                {
                    Title = "Project Required",
                    Content = ex.Message,
                    CssClass = "e-toast-warning",
                    Icon = "e-warning toast-icons"
                });
            }
            catch (Exception ex)
            {
                await ToastObj.ShowAsync(new ToastModel
                {
                    Title = "Allocation Failed",
                    Content = ex.Message,
                    CssClass = "e-toast-danger",
                    Icon = "e-error toast-icons"
                });
            }
        }

        private int _allocationWorkspaceTabIndex = 0;
        private string AllocationDialogResourceSearchText { get; set; } = string.Empty;

        private readonly List<string> _allocationTaskTypeOptions = new()
        {
            //"Non-Fixed",
            "FixedDuration"
        };

        private bool IsSelectedTaskParent =>
            SelectedTask?.Id is int taskId && taskId > 0 && IsTaskParent(taskId);

        private IEnumerable<ResourceAssignmentViewModel> FilteredAllocationDialogResources
        {
            get
            {
                IEnumerable<ResourceAssignmentViewModel> query = ResourceAssignmentCollection;

                if (!string.IsNullOrWhiteSpace(AllocationDialogResourceSearchText))
                {
                    var term = AllocationDialogResourceSearchText.Trim();

                    query = query.Where(x =>
                        (!string.IsNullOrWhiteSpace(x.ResourceName) &&
                         x.ResourceName.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                        (!string.IsNullOrWhiteSpace(x.Role) &&
                         x.Role.Contains(term, StringComparison.OrdinalIgnoreCase)) ||
                        x.ResourceId.ToString().Contains(term, StringComparison.OrdinalIgnoreCase));
                }

                return query.OrderByDescending(IsSelectedAllocationResource)
                            .ThenBy(x => x.ResourceName);
            }
        }

        private IEnumerable<ResourceAssignmentViewModel> SelectedAllocationResources =>
            ResourceAssignmentCollection
                .Where(x => IsSelectedAllocationResource(x) && x.Unit > 0)
                .OrderBy(x => x.ResourceName);

        private bool IsSelectedAllocationResource(ResourceAssignmentViewModel resource)
        {
            return resource is not null &&
                   IsResourceSelectedForSelectedTask(resource.ResourceId);
        }

        private bool IsResourceSelectedForSelectedTask(int resourceId)
        {
            if (SelectedTask?.Id is null)
                return false;

            return AssignmentCollection.Any(a =>
                a.TaskId == SelectedTask.Id.Value &&
                a.ResourceId == resourceId &&
                (a.IsSelected || a.Unit > 0));
        }

        private void OnAllocationDialogResourceSearchInput(InputEventArgs args)
        {
            AllocationDialogResourceSearchText = args?.Value?.ToString() ?? string.Empty;
        }

        private void OnAllocationResourceCheckedChanged(
            Microsoft.AspNetCore.Components.ChangeEventArgs args,
            int resourceId)
        {
            var isChecked = args?.Value is bool checkedValue && checkedValue;

            OnCheckboxChanged(resourceId, isChecked);

            var resource = ResourceAssignmentCollection.FirstOrDefault(x => x.ResourceId == resourceId);

            if (resource is not null)
            {
                resource.IsSelected = isChecked;

                if (!isChecked)
                    resource.Unit = 0;
            }

            RecalculateSelectedAllocationUnits();

            StateHasChanged();
        }

        private void OnAllocationResourceUnitChanged(
            ResourceAssignmentViewModel resource,
            double value)
        {
            if (resource is null || SelectedTask?.Id is null)
                return;

            var safeValue = Math.Max(0, Math.Round(value, 2));
            var maxAssignable = GetMaxAssignableUnitsForResource(resource.ResourceId);

            if (safeValue > maxAssignable)
            {
                safeValue = maxAssignable;

                _ = ToastObj.ShowAsync(Toast[6]);
            }

            resource.Unit = safeValue;

            var existing = AssignmentCollection.FirstOrDefault(a =>
                a.ResourceId == resource.ResourceId &&
                a.TaskId == SelectedTask.Id.Value);

            if (safeValue > 0)
            {
                resource.IsSelected = true;

                if (existing is null)
                {
                    AssignmentCollection.Add(new AssignmentModel
                    {
                        Id = tempId--,
                        ProjectCode = SelectedTask.ProjectCode ?? 0,
                        TaskId = SelectedTask.Id.Value,
                        ResourceId = resource.ResourceId,
                        Unit = safeValue,
                        IsSelected = true
                    });
                }
                else
                {
                    existing.Unit = safeValue;
                    existing.IsSelected = true;
                }
            }
            else
            {
                resource.IsSelected = false;

                if (existing is not null)
                    AssignmentCollection.Remove(existing);
            }

            RecalculateSelectedAllocationUnits();

            if (SelectedTask is not null)
                OnProgressChanged(SelectedTask.Progress);

            StateHasChanged();
        }

        private void IncreaseAllocationUnit(ResourceAssignmentViewModel resource)
        {
            if (resource is null)
                return;

            var nextValue = resource.Unit + 1;
            OnAllocationResourceUnitChanged(resource, nextValue);
        }

        private void DecreaseAllocationUnit(ResourceAssignmentViewModel resource)
        {
            if (resource is null)
                return;

            var nextValue = Math.Max(0, resource.Unit - 1);
            OnAllocationResourceUnitChanged(resource, nextValue);
        }

        private void RemoveAllocationResource(ResourceAssignmentViewModel resource)
        {
            if (resource is null)
                return;

            OnAllocationResourceUnitChanged(resource, 0);
        }

        private void RecalculateSelectedAllocationUnits()
        {
            if (SelectedTask?.Id is null)
            {
                accumulatedtotalSelectedUnits = 0;
                return;
            }

            accumulatedtotalSelectedUnits = ResourceAssignmentCollection
                .Where(x => IsResourceSelectedForSelectedTask(x.ResourceId))
                .Sum(x => x.Unit);
        }

        private double GetTotalSelectedUnits()
        {
            return SelectedAllocationResources.Sum(x => x.Unit);
        }

        private int GetSelectedResourceCount()
        {
            return SelectedAllocationResources.Count();
        }

        private double GetRemainingWorkAfterAllocation()
        {
            var work = SelectedTask?.Work ?? 0;
            var allocated = GetTotalSelectedUnits();

            return Math.Max(0, work - allocated);
        }

        private double GetResourceMaxUnit(int resourceId)
        {
            return ResourceCollection.FirstOrDefault(x => x.Id == resourceId)?.MaxUnit ?? 0;
        }

        private double GetResourceOtherAssignedUnits(int resourceId)
        {
            if (SelectedTask?.Id is null)
                return 0;

            return AssignmentCollection
                .Where(a => a.ResourceId == resourceId && a.TaskId != SelectedTask.Id.Value)
                .Sum(a => a.Unit);
        }

        private double GetAvailableUnitsForResource(int resourceId)
        {
            var max = GetResourceMaxUnit(resourceId);
            var otherAssigned = GetResourceOtherAssignedUnits(resourceId);

            return Math.Max(0, max - otherAssigned);
        }

        private double GetMaxAssignableUnitsForResource(int resourceId)
        {
            var resource = ResourceAssignmentCollection.FirstOrDefault(x => x.ResourceId == resourceId);
            var currentTaskUnit = resource?.Unit ?? 0;

            return GetAvailableUnitsForResource(resourceId) + currentTaskUnit;
        }

        private double GetResourceWorkloadPercent(int resourceId)
        {
            var max = GetResourceMaxUnit(resourceId);

            if (max <= 0)
                return 0;

            var current = ResourceAssignmentCollection
                .FirstOrDefault(x => x.ResourceId == resourceId)?.Unit ?? 0;

            var used = GetResourceOtherAssignedUnits(resourceId) + current;

            return Math.Clamp((used / max) * 100, 0, 100);
        }

        private string GetResourceAvailabilityText(int resourceId)
        {
            var available = GetAvailableUnitsForResource(resourceId);
            var workload = GetResourceWorkloadPercent(resourceId);

            if (available <= 0)
                return "Fully Allocated";

            if (workload >= 80)
                return "Partially Available";

            return "Available";
        }

        private string GetResourceAvailabilityClass(int resourceId)
        {
            var text = GetResourceAvailabilityText(resourceId);

            return text switch
            {
                "Available" => "availability-chip available",
                "Partially Available" => "availability-chip partial",
                "Fully Allocated" => "availability-chip blocked",
                _ => "availability-chip"
            };
        }

        private int GetTotalDependencyCount()
        {
            return TaskCollectionForAssignment
                .Count(x => x.Id.HasValue && x.Id.Value > 0);
        }

        private int GetCompletedDependencyCount()
        {
            return TaskCollectionForAssignment
                .Count(x => x.Progress >= 100 ||
                            string.Equals(x.Status, "Completed", StringComparison.OrdinalIgnoreCase));
        }

        private int GetInProgressDependencyCount()
        {
            return TaskCollectionForAssignment
                .Count(x => x.Progress > 0 &&
                            x.Progress < 100);
        }

        private int GetPendingDependencyCount()
        {
            return Math.Max(0, GetTotalDependencyCount() - GetCompletedDependencyCount());
        }

        private int GetBlockingDependencyCount()
        {
            return TaskCollectionForAssignment
                .Count(x => x.Progress < 100 &&
                            !string.Equals(x.Status, "Completed", StringComparison.OrdinalIgnoreCase));
        }

        private int GetDependenciesWithOffsetCount()
        {
            return TaskCollectionForAssignment
                .Count(x => x.OffSetDisplayInt != 0);
        }

        private int GetTaskHealthScore()
        {
            var score = 100;

            if (SelectedTask is null)
                return 0;

            if (!SelectedTask.StartDate.HasValue || !SelectedTask.EndDate.HasValue)
                score -= 20;

            if (SelectedTask.StartDate.HasValue &&
                SelectedTask.EndDate.HasValue &&
                SelectedTask.EndDate.Value.Date < SelectedTask.StartDate.Value.Date)
                score -= 35;

            if (!IsSelectedTaskParent && GetSelectedResourceCount() == 0)
                score -= 20;

            if (GetBlockingDependencyCount() > 0)
                score -= 10;

            if (GetRemainingWorkAfterAllocation() > 0 && GetSelectedResourceCount() > 0)
                score -= 5;

            return Math.Clamp(score, 0, 100);
        }

        private string GetTaskHealthLabel()
        {
            var score = GetTaskHealthScore();

            if (score >= 85)
                return "Highly Ready";

            if (score >= 70)
                return "On Track";

            if (score >= 50)
                return "Needs Review";

            return "High Risk";
        }

        private string GetTaskHealthMessage()
        {
            var score = GetTaskHealthScore();

            if (score >= 85)
                return "All key indicators are in good shape.";

            if (score >= 70)
                return "Allocation can proceed, but review the highlighted items.";

            if (score >= 50)
                return "Some allocation details need attention before saving.";

            return "This allocation needs correction before confirmation.";
        }

        private string GetScheduleSummary()
        {
            if (SelectedTask?.StartDate is null || SelectedTask.EndDate is null)
                return "Schedule is not fully defined.";

            var days = (SelectedTask.EndDate.Value.Date - SelectedTask.StartDate.Value.Date).TotalDays + 1;

            return $"{days:N0} calendar day(s) between {FormatDate(SelectedTask.StartDate)} and {FormatDate(SelectedTask.EndDate)}.";
        }

        private string GetScheduleImpactText()
        {
            if (SelectedTask?.Duration is null)
                return "Not available";

            return $"{SelectedTask.Duration.Value:N0} days";
        }

        private string GetScheduleImpactSubText()
        {
            return SelectedTask?.Duration > 0
                ? "Task schedule is defined."
                : "Duration still needs review.";
        }

        private string GetScheduleValidationText()
        {
            if (SelectedTask?.StartDate is null || SelectedTask.EndDate is null)
                return "Missing dates";

            return SelectedTask.EndDate.Value.Date >= SelectedTask.StartDate.Value.Date
                ? "On track"
                : "Invalid range";
        }

        private string GetDependencyValidationText()
        {
            return GetBlockingDependencyCount() == 0
                ? "All clear"
                : $"{GetBlockingDependencyCount()} blocking";
        }

        private string GetResourceValidationText()
        {
            if (IsSelectedTaskParent)
                return "Parent task";

            return GetSelectedResourceCount() > 0
                ? "Good"
                : "Missing";
        }

        private string GetAllocationWorkspacePrimaryButtonText()
        {
            return _allocationWorkspaceTabIndex >= 3
                ? "Confirm & Allocate"
                : "Save & Next";
        }

        private void MoveAllocationWorkspaceBack()
        {
            _allocationWorkspaceTabIndex = Math.Max(0, _allocationWorkspaceTabIndex - 1);
        }

        private async Task OnAllocationWorkspacePrimaryActionAsync()
        {
            if (_allocationWorkspaceTabIndex < 3)
            {
                _allocationWorkspaceTabIndex++;
                return;
            }

            await OnDialogSave();
        }

        private static string FormatDate(DateTime? value)
        {
            return value.HasValue
                ? value.Value.ToString("dd MMM yyyy")
                : "-";
        }

        private static string FormatMoney(double value)
        {
            return $"Ksh {value:N2}";
        }

        private static string DisplayText(string? value)
        {
            return string.IsNullOrWhiteSpace(value)
                ? "-"
                : value.Trim();
        }

        private static string GetPercentWidthStyle(double value)
        {
            var safe = Math.Clamp(value, 0, 100);
            return $"width:{safe:N0}%;";
        }

        private static string GetWorkspaceStatusClass(string? status)
        {
            var value = status?.Trim().ToLowerInvariant() ?? string.Empty;

            return value switch
            {
                "completed" => "workspace-status-chip completed",
                "in progress" => "workspace-status-chip in-progress",
                "not started" => "workspace-status-chip not-started",
                _ => "workspace-status-chip neutral"
            };
        }
    }
}