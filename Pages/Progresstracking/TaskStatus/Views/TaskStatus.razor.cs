
using Microsoft.AspNetCore.Components;
using MudBlazor;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Services;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Pages.Progresstracking.TaskStatus.Models;
using SmartHouse.Pages.Projectinitialization.Tasks.Dtos;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using SmartHouse.Pages.Shared.Models;
using Syncfusion.Blazor.Grids;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Kanban;
using Syncfusion.Blazor.Notifications;
using System.Globalization;
using GridRecordDoubleClickArgs =
    Syncfusion.Blazor.Grids.RecordDoubleClickEventArgs<
        SmartHouse.Pages.Progresstracking.TaskStatus.Models.TaskExecutionCardModel>;
using KanbanCardClickArgs =
    Syncfusion.Blazor.Kanban.CardClickEventArgs<
        SmartHouse.Pages.Progresstracking.TaskStatus.Models.TaskExecutionCardModel>;
using KanbanDragArgs =
    Syncfusion.Blazor.Kanban.DragEventArgs<
        SmartHouse.Pages.Progresstracking.TaskStatus.Models.TaskExecutionCardModel>;
using TaskAssignmentModel = SmartHouse.Pages.Progresstracking.TaskStatus.Models.AssignmentModel;
using TaskResourceInfoModel = SmartHouse.Pages.Progresstracking.TaskStatus.Models.ResourceInfoModel;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Views;

public partial class TaskStatus : IAsyncDisposable
{
    [Inject] private ITaskManagementService TaskManagementService { get; set; } = default!;
    [Inject]
    private ITaskExecutionService TaskExecutionService { get; set; }= default!;
    [Inject]
    private ITaskExecutionQueryService TaskExecutionQueryService { get; set; }= default!;
    [Inject]
    private IExecutionRealtimeClient ExecutionRealtimeClient{get;set;} = default!;
    private readonly SemaphoreSlim _realtimeReloadGate =new(1, 1);
    private CancellationTokenSource? _realtimeDebounceCts;
    private string? _realtimeProjectCode;
    private bool _realtimeEventSubscribed;
    private bool _isDisposed;
    private const string ViewExecutionFlow = "execution-flow";
    private const string ViewTaskGrid = "task-grid";
    private List<TaskExecutionProjection> _executionStates = [];
    private bool _isExecutionCommandRunning;
    private readonly CancellationTokenSource _disposeCts = new();

    private SfToast? _toast;
    private SfKanban<TaskExecutionCardModel>? _kanban;
    private SfGrid<TaskExecutionCardModel>? _taskGrid;
    private readonly List<TaskFilterOption> _statusOptions =
    [
        new() { Text = "All execution states", Value = "All" },
        new() { Text = "Prepared", Value = nameof(TaskExecutionState.Prepared) },
        new() { Text = "Executing", Value = nameof(TaskExecutionState.Executing) },
        new() { Text = "Paused", Value = nameof(TaskExecutionState.Paused) },
        new() { Text = "Blocked", Value = nameof(TaskExecutionState.Blocked) },
        new() { Text = "Verifying", Value = nameof(TaskExecutionState.Verifying) },
        new() { Text = "Completed", Value = nameof(TaskExecutionState.Completed) },
        new() { Text = "Cancelled", Value = nameof(TaskExecutionState.Cancelled) }
    ];

    private readonly List<TaskFilterOption> _priorityOptions =
    [
        new() { Text = "All priorities", Value = "All" },
        new() { Text = "Critical", Value = "Critical" },
        new() { Text = "High", Value = "High" },
        new() { Text = "Medium", Value = "Medium" },
        new() { Text = "Low", Value = "Low" }
    ];

    private List<TaskInfModel> _tasks = [];
    private List<TaskResourceInfoModel> _resources = [];
    private List<TaskAssignmentModel> _assignments = [];
    private List<TaskExecutionCardModel> _executionCards = [];
    private List<TaskExecutionCardModel> _visibleCards = [];

    private TaskExecutionCardModel? _selectedTask;
    private TaskAccessRights _taskRights = new();

    private string _activeView = ViewExecutionFlow;
    private string _searchText = string.Empty;
    private string _statusFilter = "All";
    private string _priorityFilter = "All";
    private bool _showParentTasks = true;
    private bool _isLoading;
    private bool _isRefreshing;
    private bool _hasLoaded;

    private string? _draggedCardId;
    private string? _dragSourceLane;

    private bool _workspaceVisible;
    private int? _workspaceTaskId;
    private bool _lifecycleDialogVisible;

    private int TotalTaskCount => _executionCards.Count;
    private int ReadyTaskCount => _executionCards.Count(x =>
        x.ExecutionState is TaskExecutionState.Draft or
            TaskExecutionState.Planned or
            TaskExecutionState.Prepared);

    private int ActiveTaskCount => _executionCards.Count(x =>
        x.ExecutionState is TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked or
            TaskExecutionState.Verifying);

    private int CompletedTaskCount => _executionCards.Count(x =>
        x.ExecutionState == TaskExecutionState.Completed);
    private int DelayedTaskCount => _executionCards.Count(x => x.IsDelayed);
    private int CriticalTaskCount => _executionCards.Count(x =>
        x.IsCritical &&
        x.Progress < 100 &&
        x.ExecutionState is not
            (TaskExecutionState.Completed or TaskExecutionState.Cancelled));

    private double OverallProgress
    {
        get
        {
            var deliveryTasks = _executionCards
                .Where(x =>
                    !x.IsParent &&
                    x.ExecutionState != TaskExecutionState.Cancelled)
                .ToList();
            if (deliveryTasks.Count == 0)
                return 0;

            var totalWeight = deliveryTasks.Sum(x => x.Duration > 0 ? x.Duration : 1);
            if (totalWeight <= 0)
                return deliveryTasks.Average(x => x.Progress);

            return deliveryTasks.Sum(x => x.Progress * (x.Duration > 0 ? x.Duration : 1)) / totalWeight;
        }
    }

    private int ActiveFilterCount =>
        (string.Equals(_statusFilter, "All", StringComparison.OrdinalIgnoreCase) ? 0 : 1) +
        (string.Equals(_priorityFilter, "All", StringComparison.OrdinalIgnoreCase) ? 0 : 1) +
        (string.IsNullOrWhiteSpace(_searchText) ? 0 : 1) +
        (_showParentTasks ? 0 : 1);

    protected override async Task OnInitializedAsync()
    {
        try
        {
            _taskRights = await TaskManagementService.GetCurrentUserRightsAsync(_disposeCts.Token);

            //if (_taskRights.CanView)
            //    await LoadDataAsync(preserveSelection: false);
            //else
            //    _hasLoaded = true;
            if (_taskRights.CanView)
            {
                await LoadDataAsync(preserveSelection: false);
                await InitializeExecutionRealtimeAsync();
            }
            else
            {
                _hasLoaded = true;
            }
        }
        catch (Exception ex)
        {
            _hasLoaded = true;
            await ShowToastAsync(
                "Task Access Failed",
                ex.Message,
                "e-toast-danger",
                "e-error toast-icons");
        }
    }

    //private async Task LoadDataAsync(bool preserveSelection)
    //{
    //    if (_isLoading)
    //        return;

    //    var selectedTaskId = preserveSelection ? _selectedTask?.TaskId : null;
    //    _isLoading = true;

    //    try
    //    {
    //        var cancellationToken = _disposeCts.Token;

    //        var taskRequest = taskstsrepository.GetTasksAsync(cancellationToken);
    //        var resourceRequest = taskstsrepository.GetResourcesAsync(cancellationToken);
    //        var assignmentRequest = taskstsrepository.GetAssignmentsAsync(cancellationToken);

    //        await Task.WhenAll(taskRequest, resourceRequest, assignmentRequest);

    //        _tasks = (await taskRequest).ToList();
    //        _resources = (await resourceRequest).ToList();
    //        _assignments = (await assignmentRequest).ToList();

    //        BuildExecutionCards();
    //        ApplyFilters();

    //        _selectedTask = selectedTaskId.HasValue
    //            ? _executionCards.FirstOrDefault(x => x.TaskId == selectedTaskId.Value)
    //            : _executionCards.FirstOrDefault(x => !x.IsParent) ?? _executionCards.FirstOrDefault();

    //        _hasLoaded = true;
    //    }
    //    catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
    //    {
    //        // The page is being disposed.
    //    }
    //    catch (Exception ex)
    //    {
    //        await ShowToastAsync(
    //            "Task Status Load Failed",
    //            ex.Message,
    //            "e-toast-danger",
    //            "e-error toast-icons");
    //    }
    //    finally
    //    {
    //        _isLoading = false;
    //        await InvokeAsync(StateHasChanged);
    //    }
    //}

    private async Task LoadDataAsync(bool preserveSelection)
    {
        if (_isLoading)
            return;
        var selectedTaskId = preserveSelection ? _selectedTask?.TaskId : null;
        _isLoading = true;
        try
        {
            var cancellationToken = _disposeCts.Token;
            var taskRequest = taskstsrepository.GetTasksAsync(cancellationToken);
            var resourceRequest = taskstsrepository.GetResourcesAsync(cancellationToken);
            var assignmentRequest = taskstsrepository.GetAssignmentsAsync(cancellationToken);
            var executionStateRequest = TaskExecutionQueryService.GetCurrentProjectStatesAsync(cancellationToken);
            await Task.WhenAll(
                taskRequest,
                resourceRequest,
                assignmentRequest,
                executionStateRequest);

            _tasks = (await taskRequest).ToList();
            _resources = (await resourceRequest).ToList();
            _assignments = (await assignmentRequest).ToList();
            _executionStates = (await executionStateRequest).ToList();

            BuildExecutionCards();
            ApplyFilters();

            _selectedTask = selectedTaskId.HasValue
                ? _executionCards.FirstOrDefault(
                    task => task.TaskId == selectedTaskId.Value)
                : _executionCards.FirstOrDefault(task => !task.IsParent)
                  ?? _executionCards.FirstOrDefault();

            _hasLoaded = true;
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // The page is being disposed.
        }
        catch (Exception ex)
        {
            await ShowToastAsync(
                "Task Status Load Failed",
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
    private void BuildExecutionCards()
    {
        var parentTaskIds = _tasks
            .Select(x => x.ParentId)
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => int.TryParse(x, out var parsed) ? parsed : 0)
            .Where(x => x > 0)
            .ToHashSet();

        var resourceMap = _resources.ToDictionary(x => x.Id);
        var assignmentsByTask = _assignments
            .Where(x => x.TaskId > 0 && x.ResourceId > 0 && x.Unit > 0 && x.IsSelected)
            .GroupBy(x => x.TaskId)
            .ToDictionary(x => x.Key, x => x.ToList());
        var executionStateMap = _executionStates
            .GroupBy(state => BuildExecutionKey(
                state.ProjectCode,
                state.TaskId))
            .ToDictionary(
                group => group.Key,
                group => group.Single(),
                StringComparer.OrdinalIgnoreCase);
                _executionCards = _tasks
            .Where(x => x.Id > 0)
            .Select(task =>
            {
                
                var taskAssignments = assignmentsByTask.GetValueOrDefault(task.Id!.Value) ?? [];
                var assignedResources = taskAssignments
                    .Select(assignment =>
                    {
                        resourceMap.TryGetValue(assignment.ResourceId, out var resource);

                        var name = string.IsNullOrWhiteSpace(resource?.Name)
                            ? $"Resource {assignment.ResourceId}"
                            : resource.Name!.Trim();

                        return new TaskResourceBadgeModel
                        {
                            ResourceId = assignment.ResourceId,
                            Name = name,
                            Role = resource?.Group?.Trim() ?? string.Empty,
                            Unit = assignment.Unit,
                            Initials = GetInitials(name)
                        };
                    })
                    .OrderBy(x => x.Name)
                    .ToList();

                var progress = Math.Clamp(task.Progress, 0, 100);
                var normalizedProjectCode =NormalizeProjectCode(task.ProjectCode);

                var executionKey = BuildExecutionKey(
                    normalizedProjectCode,
                    task.Id.Value);

                var hasExecutionState = executionStateMap.TryGetValue(
                    executionKey,
                    out var executionState);

                var resolvedExecutionState = executionState?.State
                    ?? ResolveLegacyExecutionState(task, progress);

                var resolvedExecutionPhase = executionState?.Phase
                    ?? ResolveLegacyExecutionPhase(task, progress);

                var status = ResolveTaskStatus(
                    task,
                    progress,
                    resolvedExecutionState);

                var isParent = parentTaskIds.Contains(task.Id.Value);
                var isDelayed = resolvedExecutionState is not
                                    (TaskExecutionState.Completed or
                                     TaskExecutionState.Cancelled) &&
                                task.EndDate.HasValue &&
                                task.EndDate.Value.Date < DateTime.Today &&
                                progress < 100;
                var isCritical = task.Critical ||
                                 string.Equals(task.Priority, "Critical", StringComparison.OrdinalIgnoreCase);

                return new TaskExecutionCardModel
                {
                    CardId = $"TASK-{task.Id.Value}",
                    TaskId = task.Id.Value,
                    ProjectCode = task.ProjectCode,
                    Name = DisplayText(task.Name),
                    Lane = ResolveLane(resolvedExecutionState, status, progress),
                    Status = status,
                    Priority = string.IsNullOrWhiteSpace(task.Priority) ? "Normal" : task.Priority.Trim(),
                    Progress = progress,
                    Work = Math.Max(0, task.Work ?? 0),
                    Duration = Math.Max(0, task.Duration ?? 0),
                    StartDate = task.StartDate,
                    EndDate = task.EndDate,
                    ParentId = task.ParentId,
                    Predecessor = task.Predecessor,
                    IsParent = isParent,
                    IsDelayed = isDelayed,
                    IsCritical = isCritical,
                    DependencyCount = ParseDependencyCount(task.Predecessor),
                    AssignedResourceCount = assignedResources.Count,
                    AssignedResources = assignedResources,
                    HasExecutionState = hasExecutionState,
                    ExecutionState = resolvedExecutionState,
                    ExecutionPhase = resolvedExecutionPhase,
                    ExecutionVersion = executionState?.Version ?? 0,
                    LastExecutionCommandCode =executionState?.LastCommandCode ?? string.Empty,
                    LastExecutionChangeAtUtc =executionState?.LastChangedAtUtc,
                    ExecutionBlockReason =executionState?.BlockReason,
                };
            })
            .OrderBy(x => x.EndDate ?? DateTime.MaxValue)
            .ThenBy(x => x.TaskId)
            .ToList();
    }

    private void ApplyFilters()
    {
        IEnumerable<TaskExecutionCardModel> query = _executionCards;

        if (!_showParentTasks)
            query = query.Where(x => !x.IsParent);

        if (!string.Equals(_statusFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x =>
                string.Equals(
                    x.ExecutionState.ToString(),
                    _statusFilter,
                    StringComparison.OrdinalIgnoreCase));
        }

        if (!string.Equals(_priorityFilter, "All", StringComparison.OrdinalIgnoreCase))
        {
            query = query.Where(x =>
                string.Equals(x.Priority, _priorityFilter, StringComparison.OrdinalIgnoreCase));
        }

        if (!string.IsNullOrWhiteSpace(_searchText))
        {
            var search = _searchText.Trim();
            query = query.Where(x =>
                x.SearchText.Contains(search, StringComparison.OrdinalIgnoreCase));
        }

        _visibleCards = query.ToList();

        if (_selectedTask is not null &&
            _visibleCards.All(x => x.TaskId != _selectedTask.TaskId))
        {
            _selectedTask = _visibleCards.FirstOrDefault();
        }
    }

    private async Task RefreshAsync()
    {
        if (!_taskRights.CanView)
            return;

        if (_isRefreshing)
            return;

        _isRefreshing = true;

        try
        {
            await LoadDataAsync(preserveSelection: true);
            await ShowToastAsync(
                "Task Status Refreshed",
                "The execution workspace now reflects the latest task information.",
                "e-toast-success",
                "e-success toast-icons");
        }
        finally
        {
            _isRefreshing = false;
        }
    }

    private void SetActiveView(string view)
    {
        _activeView = view == ViewTaskGrid ? ViewTaskGrid : ViewExecutionFlow;
    }

    private string GetViewButtonClass(string view) =>
        string.Equals(_activeView, view, StringComparison.Ordinal)
            ? "task-view-button active"
            : "task-view-button";

    private async Task OnSearchInput(InputEventArgs args)
    {
        _searchText = args.Value?.ToString() ?? string.Empty;
        ApplyFilters();
        await InvokeAsync(StateHasChanged);
    }

    private void OnStatusFilterChanged(
        Syncfusion.Blazor.DropDowns.ChangeEventArgs<string, TaskFilterOption> args)
    {
        _statusFilter = string.IsNullOrWhiteSpace(args.Value) ? "All" : args.Value;
        ApplyFilters();
    }

    private void OnPriorityFilterChanged(
        Syncfusion.Blazor.DropDowns.ChangeEventArgs<string, TaskFilterOption> args)
    {
        _priorityFilter = string.IsNullOrWhiteSpace(args.Value) ? "All" : args.Value;
        ApplyFilters();
    }

    private void ToggleParentTasks()
    {
        _showParentTasks = !_showParentTasks;
        ApplyFilters();
    }

    private void ClearFilters()
    {
        _searchText = string.Empty;
        _statusFilter = "All";
        _priorityFilter = "All";
        _showParentTasks = true;
        ApplyFilters();
    }

    private void OnKanbanCardClick(KanbanCardClickArgs args)
    {
        if (args.Data is not null)
            SelectTask(args.Data.TaskId);
    }
    private async Task OnKanbanCardDoubleClick(KanbanCardClickArgs args)
    {
        args.Cancel = true;

        if (args.Data is not null)
        {
            await OpenProgressWorkspaceAsync(
                args.Data.TaskId);
        }
    }
    //private async Task OnKanbanCardDoubleClick(KanbanCardClickArgs args)
    //{
    //    // Stop Syncfusion from opening its default Kanban edit dialog.
    //    args.Cancel = true;

    //    if (args.Data is null)
    //        return;

    //    await OpenProgressWorkspaceAsync(args.Data.TaskId);
    //}

    private async Task OnKanbanDragStart(KanbanDragArgs args)
    {
        var card = args.Data?.FirstOrDefault();

        if (card is null)
        {
            args.Cancel = true;
            return;
        }

        if (!_taskRights.CanUpdate)
        {
            args.Cancel = true;

            await ShowToastAsync(
                "Execution Access Required",
                "You do not have permission to start tasks.",
                "e-toast-warning",
                "e-warning toast-icons");

            return;
        }

        if (_isExecutionCommandRunning)
        {
            args.Cancel = true;

            await ShowToastAsync(
                "Execution Command In Progress",
                "Wait for the current task command to finish.",
                "e-toast-info",
                "e-info toast-icons");

            return;
        }

        if (card.IsParent)
        {
            args.Cancel = true;

            await ShowToastAsync(
                "Roll-up Task Protected",
                "Parent tasks are calculated from their delivery tasks and cannot be started directly.",
                "e-toast-warning",
                "e-warning toast-icons");

            return;
        }

        if (!card.HasExecutionState ||
            card.ExecutionVersion <= 0)
        {
            args.Cancel = true;

            await ShowToastAsync(
                "Execution State Missing",
                "This task does not have a valid execution-state record. Refresh the page before trying again.",
                "e-toast-danger",
                "e-error toast-icons");

            return;
        }

        if (card.ExecutionState != TaskExecutionState.Prepared)
        {
            args.Cancel = true;

            await ShowToastAsync(
                "Task Cannot Be Started",
                GetStateStartRestrictionMessage(card.ExecutionState),
                "e-toast-warning",
                "e-warning toast-icons");

            return;
        }

        _draggedCardId = card.CardId;
        _dragSourceLane = card.Lane;
    }
    //private void OnKanbanDragStart(KanbanDragArgs args)
    //{
    //    if (!_taskRights.CanUpdate)
    //    {
    //        args.Cancel = true;
    //        return;
    //    }

    //    var card = args.Data?.FirstOrDefault();
    //    if (card is null)
    //        return;

    //    _draggedCardId = card.CardId;
    //    _dragSourceLane = card.Lane;

    //    if (card.IsParent)
    //        args.Cancel = true;
    //}

    private async Task OnKanbanDragStop(
    KanbanDragArgs args)
    {
        var card = args.Data?.FirstOrDefault();

        if (card is null)
            return;

        var originalLane = _dragSourceLane ?? card.Lane;
        var requestedLane = card.Lane;

        // The browser is never allowed to become authoritative.
        // Revert the local mutation before sending the command.
        args.Cancel = true;
        card.Lane = originalLane;

        try
        {
            if (string.Equals(
                    originalLane,
                    requestedLane,
                    StringComparison.Ordinal))
            {
                return;
            }

            var transitionError = ValidateExecutionTransition(
                card,
                originalLane,
                requestedLane);

            if (!string.IsNullOrWhiteSpace(transitionError))
            {
                await ShowToastAsync(
                    "Transition Not Applied",
                    transitionError,
                    "e-toast-warning",
                    "e-warning toast-icons");

                return;
            }

            if (_isExecutionCommandRunning)
            {
                await ShowToastAsync(
                    "Execution Command In Progress",
                    "Wait for the current command to finish before starting another task.",
                    "e-toast-info",
                    "e-info toast-icons");

                return;
            }

            _isExecutionCommandRunning = true;

            var commandId = Guid.NewGuid();

            var command = new StartTaskCommand
            {
                CommandId = commandId,
                CorrelationId = commandId,
                TaskId = card.TaskId,
                ExpectedVersion = card.ExecutionVersion,
                Source = "TaskStatus.Kanban",
                Comment =
                    "Task started from the Task Execution Command Center."
            };

            var result = await TaskExecutionService.StartAsync(
                command,
                _disposeCts.Token);

            if (!result.Succeeded)
            {
                await ShowToastAsync(
                    GetExecutionFailureTitle(result),
                    BuildExecutionFailureMessage(result),
                    result.Code ==ExecutionResultCodes.ReadinessFailed
                        ? "e-toast-warning"
                        : "e-toast-danger",
                    result.Code ==ExecutionResultCodes.ReadinessFailed
                        ? "e-warning toast-icons"
                        : "e-error toast-icons");

                await LoadDataAsync(preserveSelection: true);
                return;
            }

            await LoadDataAsync(preserveSelection: true);
            SelectTask(card.TaskId);

            var readinessText =
                $" Readiness score: {result.ReadinessScore:0}%.";

            await ShowToastAsync(
                "Task Execution Started",
                $"{card.Name} is now in live delivery.{readinessText}",
                "e-toast-success",
                "e-success toast-icons");

            await ShowToastAsync(
                "Task Execution Started",
                $"{card.Name} is now in live delivery.{readinessText}",
                "e-toast-success",
                "e-success toast-icons");
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // The page is being disposed.
        }
        catch (Exception ex)
        {
            await LoadDataAsync(preserveSelection: true);

            await ShowToastAsync(
                "Execution Command Failed",
                ex.Message,
                "e-toast-danger",
                "e-error toast-icons");
        }
        finally
        {
            _isExecutionCommandRunning = false;
            _draggedCardId = null;
            _dragSourceLane = null;

            await InvokeAsync(StateHasChanged);
        }
    }
    private async Task InitializeExecutionRealtimeAsync()
    {
        var projectCode = ResolveLoadedProjectCode();

        if (string.IsNullOrWhiteSpace(projectCode))
            return;

        if (!_realtimeEventSubscribed)
        {
            ExecutionRealtimeClient.UpdateReceived -=
                OnExecutionRealtimeUpdateAsync;

            ExecutionRealtimeClient.UpdateReceived +=
                OnExecutionRealtimeUpdateAsync;

            _realtimeEventSubscribed = true;
        }

        if (string.Equals(
                _realtimeProjectCode,
                projectCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (!string.IsNullOrWhiteSpace(_realtimeProjectCode))
        {
            await ExecutionRealtimeClient.LeaveProjectAsync(
                _realtimeProjectCode,
                _disposeCts.Token);
        }

        await ExecutionRealtimeClient.JoinProjectAsync(
            projectCode,
            _disposeCts.Token);

        _realtimeProjectCode = projectCode;
    }

    private string? ResolveLoadedProjectCode()
    {
        int? projectCode = _executionCards
            .Select(card => card.ProjectCode)
            .Concat(_tasks.Select(task => task.ProjectCode))
            .FirstOrDefault(code =>
                code.HasValue &&
                code.Value > 0);

        return projectCode?.ToString(
            CultureInfo.InvariantCulture);
    }

    private async Task OnExecutionRealtimeUpdateAsync(
        ExecutionRealtimeUpdate update)
    {
        if (_isDisposed ||
            _disposeCts.IsCancellationRequested ||
            !_taskRights.CanView)
        {
            return;
        }

        if (update.Topic is not
            ExecutionRealtimeEventNames.TaskExecutionChanged and not
            ExecutionRealtimeEventNames.ProjectProgressChanged)
        {
            return;
        }

        if (string.IsNullOrWhiteSpace(_realtimeProjectCode) ||
            !string.Equals(
                update.ProjectCode,
                _realtimeProjectCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        var nextDebounceCts =
            CancellationTokenSource.CreateLinkedTokenSource(
                _disposeCts.Token);

        var previousDebounceCts =
            Interlocked.Exchange(
                ref _realtimeDebounceCts,
                nextDebounceCts);

        previousDebounceCts?.Cancel();
        previousDebounceCts?.Dispose();

        var lockAcquired = false;

        try
        {
            await Task.Delay(
                TimeSpan.FromMilliseconds(250),
                nextDebounceCts.Token);

            await _realtimeReloadGate.WaitAsync(
                nextDebounceCts.Token);

            lockAcquired = true;

            await InvokeAsync(
                () => LoadDataAsync(
                    preserveSelection: true));
        }
        catch (OperationCanceledException)
            when (nextDebounceCts.IsCancellationRequested ||
                  _disposeCts.IsCancellationRequested)
        {
            // A newer event replaced this refresh,
            // or the component is being disposed.
        }
        finally
        {
            if (lockAcquired)
                _realtimeReloadGate.Release();

            if (ReferenceEquals(
                    Interlocked.CompareExchange(
                        ref _realtimeDebounceCts,
                        null,
                        nextDebounceCts),
                    nextDebounceCts))
            {
                nextDebounceCts.Dispose();
            }
        }
    }
    //private async Task OnKanbanDragStop(KanbanDragArgs args)
    //{
    //    var card = args.Data?.FirstOrDefault();
    //    if (card is null)
    //        return;

    //    var originalLane = _dragSourceLane ?? card.Lane;
    //    var targetLane = card.Lane;

    //    try
    //    {
    //        if (card.IsParent)
    //        {
    //            args.Cancel = true;
    //            card.Lane = originalLane;

    //            await ShowToastAsync(
    //                "Roll-up Task Protected",
    //                "Parent tasks are calculated from their children and cannot be moved manually.",
    //                "e-toast-warning",
    //                "e-warning toast-icons");
    //            return;
    //        }

    //        if (string.Equals(originalLane, targetLane, StringComparison.Ordinal))
    //            return;

    //        var validationMessage = ValidateLaneTransition(card, originalLane, targetLane);
    //        if (!string.IsNullOrWhiteSpace(validationMessage))
    //        {
    //            args.Cancel = true;
    //            card.Lane = originalLane;

    //            await ShowToastAsync(
    //                "Transition Not Applied",
    //                validationMessage,
    //                "e-toast-warning",
    //                "e-warning toast-icons");
    //            return;
    //        }

    //        var status = targetLane switch
    //        {
    //            TaskExecutionLanes.Active => "In Progress",
    //            TaskExecutionLanes.Completed => "Completed",
    //            _ => "Not Started"
    //        };

    //        await taskstsrepository.UpdateTaskExecutionStatusAsync(
    //            card.TaskId,
    //            status,
    //            _disposeCts.Token);

    //        await LoadDataAsync(preserveSelection: true);

    //        await ShowToastAsync(
    //            "Execution State Updated",
    //            $"{card.Name} moved to {GetLaneTitle(targetLane)}.",
    //            "e-toast-success",
    //            "e-success toast-icons");
    //    }
    //    catch (Exception ex)
    //    {
    //        args.Cancel = true;
    //        card.Lane = originalLane;

    //        await ShowToastAsync(
    //            "Transition Failed",
    //            ex.Message,
    //            "e-toast-danger",
    //            "e-error toast-icons");
    //    }
    //    finally
    //    {
    //        _draggedCardId = null;
    //        _dragSourceLane = null;
    //    }
    //}

    private static string? ValidateExecutionTransition(
        TaskExecutionCardModel card,
        string originalLane,
        string requestedLane)
    {
        if (!card.HasExecutionState ||
            card.ExecutionVersion <= 0)
        {
            return "The task does not have a valid execution-state record.";
        }

        if (card.IsParent)
        {
            return "Roll-up tasks cannot be executed directly.";
        }

        var isStartTransition =
            string.Equals(
                originalLane,
                TaskExecutionLanes.Ready,
                StringComparison.Ordinal) &&
            string.Equals(
                requestedLane,
                TaskExecutionLanes.Active,
                StringComparison.Ordinal);

        if (isStartTransition)
        {
            return card.ExecutionState == TaskExecutionState.Prepared
                ? null
                : GetStateStartRestrictionMessage(card.ExecutionState);
        }

        if (string.Equals(
                requestedLane,
                TaskExecutionLanes.Completed,
                StringComparison.Ordinal))
        {
            return "Task completion requires verified progress and will be handled by the controlled Complete Task command.";
        }

        if (string.Equals(
                requestedLane,
                TaskExecutionLanes.Ready,
                StringComparison.Ordinal))
        {
            return "Returning a live task to the launch queue requires a controlled pause, cancel, or reopen command.";
        }

        return "This execution transition is not currently supported by drag and drop.";
    }
    private static string GetStateStartRestrictionMessage(
    TaskExecutionState state)
    {
        return state switch
        {
            TaskExecutionState.Draft =>
                "The task is still in draft and must be planned and prepared first.",

            TaskExecutionState.Planned =>
                "The task has been planned but has not completed its preparation controls.",

            TaskExecutionState.Executing =>
                "The task is already being executed.",

            TaskExecutionState.Paused =>
                "The task is paused and must use the Resume Task command.",

            TaskExecutionState.Blocked =>
                "The task is blocked and must be unblocked before execution continues.",

            TaskExecutionState.Verifying =>
                "The task is undergoing verification and cannot be started again.",

            TaskExecutionState.Completed =>
                "The task is completed and requires a controlled Reopen Task command.",

            TaskExecutionState.Cancelled =>
                "The task has been cancelled and cannot be started.",

            _ =>
                $"A task in the {state} state cannot be started."
        };
    }
    private static string GetExecutionFailureTitle(
    ExecutionCommandResult result)
    {
        return result.Code switch
        {
            ExecutionResultCodes.ReadinessFailed =>
                "Task Is Not Ready",

            ExecutionResultCodes.ConcurrencyConflict =>
                "Task Changed",

            ExecutionResultCodes.AccessDenied =>
                "Execution Access Denied",

            ExecutionResultCodes.InvalidState =>
                "Invalid Execution State",

            ExecutionResultCodes.TaskNotFound =>
                "Task Not Found",

            _ =>
                "Task Could Not Be Started"
        };
    }

    private static string BuildExecutionFailureMessage(ExecutionCommandResult result)
    {
        var issueMessages = result.Issues
            .Where(issue => issue.IsBlocking)
            .Select(issue => issue.Message?.Trim())
            .Where(message => !string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(3)
            .ToList();

        if (issueMessages.Count == 0)
            return result.Message;

        return $"{result.Message} {string.Join(" ", issueMessages)}";
    }

    private void OnGridRowSelected(RowSelectEventArgs<TaskExecutionCardModel> args)
    {
        if (args.Data is not null)
            SelectTask(args.Data.TaskId);
    }

    private async Task OnGridRecordDoubleClick(GridRecordDoubleClickArgs args)
    {
        if (args.RowData is not null)
            await OpenProgressWorkspaceAsync(args.RowData.TaskId);
    }

    private void SelectTask(int taskId)
    {
        _selectedTask = _executionCards.FirstOrDefault(x => x.TaskId == taskId);
    }

    private async Task OpenSelectedTaskWorkspaceAsync()
    {
        if (_selectedTask is null)
        {
            await ShowToastAsync(
                "Selection Required",
                "Select a task before opening the progress workspace.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        await OpenProgressWorkspaceAsync(_selectedTask.TaskId);
    }

    private bool HasLifecycleCommands(TaskExecutionCardModel? card)
    {
        if (card is null ||
            card.IsParent ||
            !card.HasExecutionState ||
            card.ExecutionVersion <= 0)
        {
            return false;
        }

        return card.ExecutionState is
            TaskExecutionState.Prepared or
            TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked or
            TaskExecutionState.Verifying or
            TaskExecutionState.Completed or
            TaskExecutionState.Cancelled;
    }

    private async Task OpenLifecycleDialogAsync()
    {
        if (_selectedTask is null)
        {
            await ShowToastAsync(
                "Selection Required",
                "Select a delivery task before opening lifecycle controls.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        if (!_taskRights.CanUpdate)
        {
            await ShowToastAsync(
                "Lifecycle Access Required",
                "You do not have rights to submit task lifecycle commands.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        if (!HasLifecycleCommands(_selectedTask))
        {
            await ShowToastAsync(
                "Lifecycle Command Unavailable",
                "This task does not currently expose a lifecycle command.",
                "e-toast-info",
                "e-info toast-icons");
            return;
        }

        _lifecycleDialogVisible = true;
    }

    private async Task HandleLifecycleChangedAsync(TaskLifecycleChangedEventArgs args)
    {
        await LoadDataAsync(preserveSelection: true);
        SelectTask(args.TaskId);

        await ShowToastAsync(
            args.State == TaskExecutionState.Completed
                ? "Workflow Request Submitted"
                : "Lifecycle Command Applied",
            args.Message,
            "e-toast-success",
            "e-success toast-icons");
    }

    private static string GetLifecycleButtonText(
        TaskExecutionCardModel card) => card.ExecutionState switch
    {
        TaskExecutionState.Completed => "Request Reopen",
        TaskExecutionState.Cancelled => "Restore Cancelled Task",
        TaskExecutionState.Blocked => "Resolve Block",
        TaskExecutionState.Paused => "Resume or Block",
        TaskExecutionState.Verifying => "Verification Controls",
        TaskExecutionState.Prepared => "Cancel Prepared Task",
        _ => "Lifecycle Controls"
    };

    private async Task OpenProgressWorkspaceAsync(int taskId)
    {
        if (!_taskRights.CanUpdate)
        {
            await ShowToastAsync(
                "Update Access Required",
                "You do not have rights to update task progress.",
                "e-toast-warning",
                "e-warning toast-icons");
            return;
        }

        var card = _executionCards.FirstOrDefault(x => x.TaskId == taskId);
        if (card is null)
            return;

        SelectTask(taskId);

        if (card.IsParent)
        {
            await ShowToastAsync(
                "Roll-up Task",
                "This task is calculated from child tasks. Update its delivery tasks instead.",
                "e-toast-info",
                "e-info toast-icons");
            return;
        }

        _workspaceTaskId = taskId;
        _workspaceVisible = true;
    }

    private async Task HandleWorkspaceSavedAsync(TaskProgressSavedEventArgs args)
    {
        _workspaceVisible = false;
        _workspaceTaskId = null;

        await LoadDataAsync(preserveSelection: false);
        SelectTask(args.TaskId);

        await ShowToastAsync(
            "Progress Update Applied",
            $"Task {args.TaskId} is now {args.Progress:0.##}% complete.",
            "e-toast-success",
            "e-success toast-icons");
    }

    private static string ResolveTaskStatus(
        TaskInfModel task,
        double progress,
        TaskExecutionState executionState)
    {
        return executionState switch
        {
            TaskExecutionState.Draft => "Draft",
            TaskExecutionState.Planned => "Planned",
            TaskExecutionState.Prepared => "Prepared",
            TaskExecutionState.Executing => "In Progress",
            TaskExecutionState.Paused => "Paused",
            TaskExecutionState.Blocked => "Blocked",
            TaskExecutionState.Verifying => "Verifying",
            TaskExecutionState.Completed => "Completed",
            TaskExecutionState.Cancelled => "Cancelled",
            _ when progress >= 100 => "Completed",
            _ when progress > 0 => "In Progress",
            _ when string.Equals(
                task.Status,
                "In Progress",
                StringComparison.OrdinalIgnoreCase) => "In Progress",
            _ => "Not Started"
        };
    }

    private static string ResolveLane(
        TaskExecutionState executionState,
        string status,
        double progress)
    {
        return executionState switch
        {
            TaskExecutionState.Completed or
            TaskExecutionState.Cancelled => TaskExecutionLanes.Completed,

            TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked or
            TaskExecutionState.Verifying => TaskExecutionLanes.Active,

            TaskExecutionState.Draft or
            TaskExecutionState.Planned or
            TaskExecutionState.Prepared => TaskExecutionLanes.Ready,

            _ when progress >= 100 ||
                   string.Equals(
                       status,
                       "Completed",
                       StringComparison.OrdinalIgnoreCase) =>
                TaskExecutionLanes.Completed,

            _ when progress > 0 ||
                   string.Equals(
                       status,
                       "In Progress",
                       StringComparison.OrdinalIgnoreCase) =>
                TaskExecutionLanes.Active,

            _ => TaskExecutionLanes.Ready
        };
    }

    private static int ParseDependencyCount(string? predecessor)
    {
        if (string.IsNullOrWhiteSpace(predecessor))
            return 0;

        return predecessor
            .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
            .Length;
    }

    private static string GetLaneTitle(string lane) => lane switch
    {
        TaskExecutionLanes.Active => "Live Delivery",
        TaskExecutionLanes.Completed => "Delivery Closed",
        _ => "Launch Queue"
    };

    private static string GetLaneCaption(string lane) => lane switch
    {
        TaskExecutionLanes.Active => "Work currently being executed",
        TaskExecutionLanes.Completed => "Verified delivery outcomes",
        _ => "Prepared and waiting to begin"
    };

    private int GetLaneCount(string lane) =>
        _visibleCards.Count(x => string.Equals(x.Lane, lane, StringComparison.Ordinal));

    private string GetCardCss(TaskExecutionCardModel card)
    {
        var classes = new List<string> { "execution-card" };

        if (_selectedTask?.TaskId == card.TaskId)
            classes.Add("selected");

        if (card.IsDelayed)
            classes.Add("delayed");

        if (card.IsCritical)
            classes.Add("critical");

        if (card.IsParent)
            classes.Add("rollup");

        return string.Join(' ', classes);
    }

    private static string GetStatusCss(string? status)
    {
        var normalized = status?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized switch
        {
            "completed" => "task-status-chip completed",
            "in progress" or "executing" => "task-status-chip in-progress",
            "prepared" or "not started" => "task-status-chip not-started",
            "paused" => "task-status-chip paused",
            "blocked" => "task-status-chip blocked",
            "verifying" => "task-status-chip verifying",
            "cancelled" => "task-status-chip cancelled",
            "draft" or "planned" => "task-status-chip neutral",
            _ => "task-status-chip neutral"
        };
    }

    private static string GetPriorityCss(string? priority)
    {
        var normalized = priority?.Trim().ToLowerInvariant() ?? string.Empty;
        return normalized switch
        {
            "critical" => "task-priority-chip critical",
            "high" => "task-priority-chip high",
            "medium" => "task-priority-chip medium",
            "low" => "task-priority-chip low",
            _ => "task-priority-chip normal"
        };
    }

    private static string GetRiskCss(TaskExecutionCardModel card)
    {
        if (card.IsDelayed || card.IsCritical)
            return "task-risk-indicator high";

        if (card.EndDate.HasValue &&
            card.EndDate.Value.Date <= DateTime.Today.AddDays(3) &&
            card.Progress < 100)
        {
            return "task-risk-indicator medium";
        }

        return "task-risk-indicator low";
    }

    private static string GetRiskText(TaskExecutionCardModel card)
    {
        if (card.ExecutionState == TaskExecutionState.Blocked)
            return "Blocked";

        if (card.ExecutionState == TaskExecutionState.Paused)
            return "Paused";

        if (card.ExecutionState == TaskExecutionState.Verifying)
            return "Verifying";

        if (card.ExecutionState == TaskExecutionState.Cancelled)
            return "Cancelled";

        if (card.IsDelayed)
            return "Delayed";

        if (card.IsCritical)
            return "Critical";

        if (card.EndDate.HasValue &&
            card.EndDate.Value.Date <= DateTime.Today.AddDays(3) &&
            card.Progress < 100)
        {
            return "Due Soon";
        }

        return "Controlled";
    }

    private static string GetTaskIcon(TaskExecutionCardModel card)
    {
        if (card.IsParent)
            return Icons.Material.Filled.AccountTree;

        return card.Lane switch
        {
            TaskExecutionLanes.Completed => Icons.Material.Filled.TaskAlt,
            TaskExecutionLanes.Active => Icons.Material.Filled.Bolt,
            _ => Icons.Material.Filled.RocketLaunch
        };
    }

    private static string FormatDate(DateTime? date) =>
        date.HasValue ? date.Value.ToString("dd MMM yyyy") : "—";

    private static string FormatHours(double value) => $"{Math.Max(0, value):N2} hrs";

    private static string FormatDuration(double value) => $"{Math.Max(0, value):N2} days";

    private static string GetInitials(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "NA";

        var parts = value
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
            return parts[0].Length > 1
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();

        return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    private static string DisplayText(string? value) =>string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();
    private static string GetRingStyle(double progress)
    {
        var safe = Math.Clamp(progress, 0, 100);
        return $"--task-progress:{safe.ToString("0.##", System.Globalization.CultureInfo.InvariantCulture)};";
    }

    private string GetProgressStyle(double progress) =>
        $"width:{Math.Clamp(progress, 0, 100):0.##}%;";

    private string GetKpiProgressStyle(int count) =>
        TotalTaskCount == 0
            ? "width:0%;"
            : $"width:{Math.Clamp((count * 100d) / TotalTaskCount, 4, 100):0.##}%;";

    private async Task ShowToastAsync(string title,string content,string cssClass,string icon)
    {
        if (_toast is null)
            return;

        await _toast.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass,
            Icon = icon
        });
    }
    private static string NormalizeProjectCode(object? projectCode)
    {
        return Convert.ToString(
                   projectCode,
                   CultureInfo.InvariantCulture)?
               .Trim()
               ?? string.Empty;
    }

    private static string BuildExecutionKey(string projectCode,int taskId)
    {
        return $"{projectCode.Trim()}::{taskId.ToString(
            CultureInfo.InvariantCulture)}";
    }

    private static TaskExecutionState ResolveLegacyExecutionState(TaskInfModel task,double progress)
    {
        if (progress >= 100 ||
            string.Equals(
                task.Status,
                "Completed",
                StringComparison.OrdinalIgnoreCase))
        {
            return TaskExecutionState.Completed;
        }

        if (progress > 0 ||
            string.Equals(
                task.Status,
                "In Progress",
                StringComparison.OrdinalIgnoreCase))
        {
            return TaskExecutionState.Executing;
        }

        return TaskExecutionState.Prepared;
    }

    private static TaskExecutionPhase ResolveLegacyExecutionPhase(TaskInfModel task,double progress)
    {
        return ResolveLegacyExecutionState(task, progress) switch
        {
            TaskExecutionState.Completed => TaskExecutionPhase.Closure,
            TaskExecutionState.Executing =>TaskExecutionPhase.Delivery,
            _ =>
                TaskExecutionPhase.Readiness
        };
    }
    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;

        if (_realtimeEventSubscribed)
        {
            ExecutionRealtimeClient.UpdateReceived -=
                OnExecutionRealtimeUpdateAsync;

            _realtimeEventSubscribed = false;
        }

        var debounceCts =
            Interlocked.Exchange(
                ref _realtimeDebounceCts,
                null);

        debounceCts?.Cancel();
        debounceCts?.Dispose();

        if (!string.IsNullOrWhiteSpace(
                _realtimeProjectCode))
        {
            try
            {
                await ExecutionRealtimeClient.LeaveProjectAsync(
                    _realtimeProjectCode,
                    CancellationToken.None);
            }
            catch
            {
                // Ignore disconnect-time failures.
            }
        }

        if (!_disposeCts.IsCancellationRequested)
            await _disposeCts.CancelAsync();

        _disposeCts.Dispose();
        _realtimeReloadGate.Dispose();
    }
}
