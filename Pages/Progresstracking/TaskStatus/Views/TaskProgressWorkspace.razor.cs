using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Readiness;
using SmartHouse.Pages.Progresstracking.TaskStatus.Models;
using SmartHouse.Pages.Projectinitialization.Tasks.Dtos;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using Syncfusion.Blazor.Notifications;
using System.Globalization;
using System.Text.RegularExpressions;
using TaskAssignmentModel =
    SmartHouse.Pages.Progresstracking.TaskStatus.Models.AssignmentModel;
using TaskResourceInfoModel =SmartHouse.Pages.Progresstracking.TaskStatus.Models.ResourceInfoModel;
namespace SmartHouse.Pages.Progresstracking.TaskStatus.Views;

public partial class TaskProgressWorkspace : IAsyncDisposable
{
    private const int GeneralStep = 0;
    private const int DependencyStep = 1;
    private const int ResourceStep = 2;
    private const int HistoryStep = 3;
    private const int ReviewStep = 4;

    private readonly CancellationTokenSource _disposeCts = new();
    private readonly SmartHouse.Pages.PublicClass.PublicClass _publicClass = new();
    [Inject]
    private ITaskProgressCommandService TaskProgressCommandService{get;set;} = default!;
    [Inject]
    private ITaskExecutionQueryService TaskExecutionQueryService{get;set;} = default!;
    [Inject] private Taskstatusrepository Repository { get; set; } = default!;
    [Inject] private ITaskManagementService TaskManagementService { get; set; } = default!;
    private TaskExecutionProjection? _executionProjection;
    private ProgressCommandResult? _lastCommandResult;
    private bool HasExecutionState =>_executionProjection is not null &&_executionProjection.Version > 0;
    private long ExecutionVersion =>_executionProjection?.Version ?? 0;
    private TaskExecutionState? CurrentExecutionState =>_executionProjection?.State;
    private TaskExecutionPhase? CurrentExecutionPhase =>_executionProjection?.Phase;
    private bool CanRecordProgress =>!_isLoading &&!_isSaving &&_loadedTaskId.HasValue &&HasExecutionState &&_taskRights.CanUpdate &&_executionProjection!.State ==TaskExecutionState.Executing;
    //private bool CanRecordProgress =>_taskRights.CanUpdate &&_executionProjection?.State == TaskExecutionState.Executing &&!_isSaving;
    private bool IsCompletionSubmission =>_editTask.Progress >= 100;
    private string ProposedCommandName =>
        IsCompletionSubmission
            ? "Submit for Verification"
            : "Record Progress";
    private IReadOnlyList<string> _invalidDependencyTokens =Array.Empty<string>();
    [Parameter] public bool Visible { get; set; }
    [Parameter] public EventCallback<bool> VisibleChanged { get; set; }
    [Parameter] public int? TaskId { get; set; }
    [Parameter] public EventCallback<TaskProgressSavedEventArgs> OnSaved { get; set; }

    private SfToast? _workspaceToast;
    private bool _dialogVisible;
    private bool _isLoading;
    private bool _isSaving;
    private int _activeStep;
    private int? _loadedTaskId;
    private string _validationMessage = string.Empty;

    private TaskAccessRights _taskRights = new();
    private TaskInfModel _originalTask = new();
    private TaskInfModel _editTask = new();
    private List<TaskInfModel> _allTasks = [];
    private List<TaskAssignmentModel> _allAssignments = [];
    private List<TaskResourceInfoModel> _allResources = [];
    private List<TaskDependencyViewModel> _dependencies = [];
    private List<TaskResourceBadgeModel> _assignedResources = [];
    private List<TaskProgressHistoryModel> _history = [];

    private double _totalAssignedUnits;
    private double _hoursPerDay;

    private bool IsLastStep => _activeStep == ReviewStep;
    private bool IsFirstStep => _activeStep == GeneralStep;

    private double ReadinessScore
    {
        get
        {
            var checks = new[]
            {
                HasValidProgressChange,
                HasAssignedResources,
                DependenciesReady,
                DependencyDatesValid,
                HasValidSchedule
            };

            return checks.Count(x => x) * 100d / checks.Length;
        }
    }

    private bool HasValidProgressChange =>
        _editTask.Progress > _originalTask.Progress &&
        _editTask.Progress is >= 0 and <= 100;

    private bool HasAssignedResources => _totalAssignedUnits > 0;
    private bool DependenciesReady => _dependencies.All(x => x.IsReady);
    private bool DependencyDatesValid => ValidateDependencyDates(out _);
    private bool HasValidSchedule =>
        _editTask.StartDate.HasValue &&
        _editTask.EndDate.HasValue &&
        _editTask.StartDate.Value.Date <= _editTask.EndDate.Value.Date;

    protected override async Task OnParametersSetAsync()
    {
        if (!Visible)
        {
            _dialogVisible = false;

            if (!_isSaving)
                ResetWorkspaceState();

            return;
        }

        _dialogVisible = true;

        if (!TaskId.HasValue ||
            TaskId.Value <= 0)
        {
            return;
        }

        if (_loadedTaskId == TaskId.Value &&
            _executionProjection is not null)
        {
            return;
        }

        await LoadWorkspaceAsync(TaskId.Value);
    }
    private async Task LoadWorkspaceAsync(int taskId)
    {
        if (_isLoading)
            return;

        _isLoading = true;
        _validationMessage = string.Empty;
        _activeStep = GeneralStep;

        try
        {
            var cancellationToken = _disposeCts.Token;

            _taskRights = await TaskManagementService.GetCurrentUserRightsAsync(cancellationToken);
            if (!_taskRights.CanUpdate)
            {
                throw new UnauthorizedAccessException(
                    "You do not have rights to update task progress.");
            }

            var taskRequest =Repository.GetTaskAsync(taskId,cancellationToken);
            var tasksRequest =Repository.GetTasksAsync(cancellationToken);
            var assignmentRequest =Repository.GetAssignmentsAsync(cancellationToken);
            var resourceRequest =Repository.GetResourcesAsync(cancellationToken);
            var historyRequest =Repository.GetTaskProgressHistoryAsync(taskId,cancellationToken);
            var executionRequest =TaskExecutionQueryService.GetCurrentProjectTaskStateAsync(taskId,cancellationToken);

            await Task.WhenAll(taskRequest,tasksRequest,assignmentRequest,resourceRequest,historyRequest,executionRequest);

            var task = await taskRequest;
            var executionProjection = await executionRequest;
            if (task is null)
            {
                throw new InvalidOperationException("The selected task could not be found in the current project.");
            }
            if (executionProjection is null)
            {
                throw new InvalidOperationException("The selected task does not have an execution-state record.");
            }
            if (executionProjection.Version <= 0)
            {
                throw new InvalidOperationException("The selected task has an invalid execution-state version.");
            }
            //if (task is null)
            //    throw new InvalidOperationException("The selected task could not be found in the current project.");
            _executionProjection = executionProjection;
            _lastCommandResult = null;
            _allTasks = (await tasksRequest).ToList();
            _allAssignments = (await assignmentRequest).ToList();
            _allResources = (await resourceRequest).ToList();
            _history = (await historyRequest).ToList();

            if (IsParentTask(taskId))
            {
                throw new InvalidOperationException(
                    "This is a roll-up task. Update one of its child delivery tasks instead.");
            }
            var stateError =GetWorkspaceStateRestrictionMessage(executionProjection.State);
            if (!string.IsNullOrWhiteSpace(stateError))
            {
                throw new InvalidOperationException(stateError);
            }
            _hoursPerDay = _publicClass.GetTimeworkaday();
            if (_hoursPerDay <= 0)
            {
                throw new InvalidOperationException(
                    "Project working hours per day are not configured. Configure Timeworkaday before recording progress.");
            }

            _originalTask = task.Clone();
            _editTask = task.Clone();
            _editTask.Progress = Math.Clamp(_editTask.Progress, 0, 100);
            _editTask.Work = Math.Max(0, _editTask.Work ?? 0);
            _editTask.Status = ResolveProposedStatus(_editTask.Progress,executionProjection.State);
            BuildAssignedResources(taskId);
            BuildDependencies();

            _loadedTaskId = taskId;
        }
        catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
        {
            // Component is being disposed.
        }
        catch (Exception ex)
        {
            _loadedTaskId = null;
            _validationMessage = ex.Message;
            await ShowToastAsync(
                "Workspace Load Failed",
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
    private void BuildDependencies()
    {
        var parseResult =
            TaskDependencyParser.Parse(_editTask.Predecessor);

        _invalidDependencyTokens =
            parseResult.InvalidTokens;

        _dependencies = parseResult.Dependencies
            .Select(parsed =>
            {
                var predecessor = _allTasks.FirstOrDefault(
                    task => task.Id == parsed.TaskId);

                if (predecessor is null)
                {
                    return new TaskDependencyViewModel
                    {
                        TaskId = parsed.TaskId,
                        TaskName = $"Missing Task {parsed.TaskId}",
                        Type = MapDependencyName(parsed.Code),
                        Code = parsed.Code,
                        Offset = parsed.Offset,
                        Progress = 0,
                        Status = "Missing",
                        IsReady = false,
                        ReadinessMessage =
                            "The predecessor task was not found."
                    };
                }

                var model = new TaskDependencyViewModel
                {
                    TaskId = parsed.TaskId,
                    TaskName = string.IsNullOrWhiteSpace(
                        predecessor.Name)
                            ? $"Task {parsed.TaskId}"
                            : predecessor.Name.Trim(),

                    Type = MapDependencyName(parsed.Code),
                    Code = parsed.Code,
                    Offset = parsed.Offset,

                    Progress = Math.Clamp(
                        predecessor.Progress,
                        0,
                        100),

                    Status = ResolveDependencyStatus(
                        predecessor.Progress)
                };

                ApplyDependencyReadiness(model);

                return model;
            })
            .ToList();
    }
    private static string? GetWorkspaceStateRestrictionMessage(TaskExecutionState state)
    {
        return state switch
        {
            TaskExecutionState.Executing =>
                null,

            TaskExecutionState.Prepared =>
                "This task has not started. Start it from the execution board before recording progress.",

            TaskExecutionState.Paused =>
                "This task is paused. Resume it before recording progress.",

            TaskExecutionState.Blocked =>
                "This task is blocked. Resolve the block and use the Unblock command before recording progress.",

            TaskExecutionState.Verifying =>
                "This task has already been submitted for completion verification.",

            TaskExecutionState.Completed =>
                "This task is completed and cannot receive additional progress.",

            TaskExecutionState.Cancelled =>
                "This task is cancelled and cannot receive progress updates.",

            TaskExecutionState.Draft =>
                "This task is still in draft and cannot receive progress.",

            TaskExecutionState.Planned =>
                "This task is planned but has not completed its readiness controls.",

            _ =>
                $"Progress cannot be recorded while the task is in the {state} state."
        };
    }

    private void BuildAssignedResources(int taskId)
    {
        var resourceMap = _allResources
            .Where(resource => resource.Id > 0)
            .GroupBy(resource => resource.Id)
            .ToDictionary(
                group => group.Key,
                group => group.First());

        var allocations = _allAssignments
            .Where(assignment =>
                assignment.TaskId == taskId &&
                assignment.ResourceId > 0 &&
                assignment.Unit > 0 &&
                assignment.IsSelected)
            .GroupBy(assignment => assignment.ResourceId)
            .Select(group => new
            {
                ResourceId = group.Key,

                Unit = group.Sum(
                    assignment =>
                        Math.Max(0, assignment.Unit))
            })
            .OrderBy(allocation => allocation.ResourceId)
            .ToList();

        _totalAssignedUnits = allocations.Sum(
            allocation => allocation.Unit);

        _assignedResources = allocations
            .Select(allocation =>
            {
                resourceMap.TryGetValue(
                    allocation.ResourceId,
                    out var resource);

                var resourceName =
                    string.IsNullOrWhiteSpace(resource?.Name)
                        ? $"Resource {allocation.ResourceId}"
                        : resource.Name.Trim();

                return new TaskResourceBadgeModel
                {
                    ResourceId = allocation.ResourceId,
                    Name = resourceName,
                    Role = resource?.Group?.Trim()
                           ?? string.Empty,
                    Unit = allocation.Unit,
                    Initials = GetInitials(resourceName)
                };
            })
            .OrderBy(resource => resource.Name)
            .ThenBy(resource => resource.ResourceId)
            .ToList();
    }
    private void ResetWorkspaceState()
    {
        _loadedTaskId = null;
        _executionProjection = null;
        _lastCommandResult = null;

        _activeStep = GeneralStep;
        _validationMessage = string.Empty;

        _originalTask = new TaskInfModel();
        _editTask = new TaskInfModel();

        _allTasks.Clear();
        _allAssignments.Clear();
        _allResources.Clear();
        _dependencies.Clear();
        _assignedResources.Clear();
        _history.Clear();

        _invalidDependencyTokens =
            Array.Empty<string>();

        _totalAssignedUnits = 0;
        _hoursPerDay = 0;
    }

    private static string ResolveDependencyStatus(double progress) => progress switch
    {
        >= 100 => "Completed",
        > 0 => "In Progress",
        _ => "Not Started"
    };
    private void RefreshDependencyReadiness()
    {
        foreach (var dependency in _dependencies)
            ApplyDependencyReadiness(dependency);
    }

    private void ApplyDependencyReadiness(TaskDependencyViewModel dependency)
    {
        if (string.Equals(
                dependency.Status,
                "Missing",
                StringComparison.OrdinalIgnoreCase))
        {
            dependency.IsReady = false;
            dependency.ReadinessMessage =
                "The predecessor task was not found.";

            return;
        }

        var isReady = dependency.Code switch
        {
            "FS" =>
                dependency.Progress >= 100,

            "FF" =>
                _editTask.Progress < 100 ||
                dependency.Progress >= 100,

            "SS" or "SF" =>
                dependency.Progress > 0,

            _ =>
                false
        };

        dependency.IsReady = isReady;

        dependency.ReadinessMessage = isReady
            ? "Dependency condition satisfied"
            : dependency.Code switch
            {
                "FS" =>
                    "Predecessor must be 100% complete",

                "FF" =>
                    "Predecessor must be complete before this task is submitted for verification",

                "SS" or "SF" =>
                    "Predecessor must have started",

                _ =>
                    "Unsupported dependency rule"
            };
    }
    private void OnProgressChanged(double value)
    {
        _editTask.Progress = Math.Clamp(value, 0, 100);
        //_editTask.Status = ResolveStatus(_editTask.Progress);
        _editTask.Status = ResolveProposedStatus(_editTask.Progress,CurrentExecutionState);
        if (_totalAssignedUnits > 0 && (_editTask.Duration ?? 0) > 0)
        {
            _editTask.Work = Math.Round(
                (_editTask.Progress / _totalAssignedUnits) *
                _editTask.Duration!.Value *
                _hoursPerDay,
                2,
                MidpointRounding.AwayFromZero);
        }

        RefreshDependencyReadiness();
        _validationMessage = string.Empty;
    }

    private void OnWorkChanged(double? value)
    {
        _editTask.Work = Math.Max(0, value ?? 0);

        var duration = _editTask.Duration ?? 0;
        if (_totalAssignedUnits > 0 && duration > 0 && _hoursPerDay > 0)
        {
            _editTask.Progress = Math.Clamp(
                Math.Round(
                    (_editTask.Work.Value / (duration * _hoursPerDay)) * _totalAssignedUnits,
                    2,
                    MidpointRounding.AwayFromZero),
                0,
                100);

            _editTask.Status = ResolveProposedStatus(_editTask.Progress,CurrentExecutionState);
        }

        RefreshDependencyReadiness();
        _validationMessage = string.Empty;
    }

    private async Task SaveAsync()
    {
        if (_isSaving)
            return;

        var validationError = ValidateSave();

        if (!string.IsNullOrWhiteSpace(validationError))
        {
            _validationMessage = validationError;

            await ShowToastAsync(
                "Update Not Applied",
                validationError,
                "e-toast-warning",
                "e-warning toast-icons");

            return;
        }

        if (_executionProjection is null)
        {
            _validationMessage =
                "The execution state is missing. Reload the workspace.";

            await ShowToastAsync(
                "Execution State Missing",
                _validationMessage,
                "e-toast-danger",
                "e-error toast-icons");

            return;
        }

        _isSaving = true;
        _validationMessage = string.Empty;
        _lastCommandResult = null;

        try
        {
            var cancellationToken = _disposeCts.Token;

            var commandId = Guid.NewGuid();
            var correlationId = commandId;

            var proposedWork = ToCommandDecimal(
                _editTask.Work ?? 0);

            ProgressCommandResult commandResult;

            if (_editTask.Progress >= 100)
            {
                commandResult =
                    await TaskProgressCommandService
                        .SubmitForVerificationAsync(
                            new SubmitTaskForVerificationCommand
                            {
                                CommandId = commandId,
                                CorrelationId = correlationId,
                                TaskId = _editTask.Id!.Value,
                                ExpectedVersion =
                                    _executionProjection.Version,
                                Work = proposedWork,
                                Notes = NormalizeCommandText(
                                    _editTask.Notes),
                                Comment =
                                    "Task submitted for completion verification from the Task Progress Workspace.",
                                Source =
                                    "TaskProgressWorkspace.SubmitForVerification"
                            },
                            cancellationToken);
            }
            else
            {
                commandResult =
                    await TaskProgressCommandService
                        .RecordProgressAsync(
                            new RecordTaskProgressCommand
                            {
                                CommandId = commandId,
                                CorrelationId = correlationId,
                                TaskId = _editTask.Id!.Value,
                                ExpectedVersion =
                                    _executionProjection.Version,
                                NewProgress = ToCommandDecimal(
                                    _editTask.Progress),
                                Work = proposedWork,
                                Notes = NormalizeCommandText(
                                    _editTask.Notes),
                                Comment =
                                    "Task progress recorded from the Task Progress Workspace.",
                                Source =
                                    "TaskProgressWorkspace.RecordProgress"
                            },
                            cancellationToken);
            }

            _lastCommandResult = commandResult;

            if (!commandResult.Succeeded)
            {
                _validationMessage =
                    BuildCommandFailureMessage(commandResult);

                await ShowToastAsync(
                    GetCommandFailureTitle(commandResult),
                    _validationMessage,
                    IsPolicyFailure(commandResult)
                        ? "e-toast-warning"
                        : "e-toast-danger",
                    IsPolicyFailure(commandResult)
                        ? "e-warning toast-icons"
                        : "e-error toast-icons");

                if (commandResult.Code ==
                    ExecutionResultCodes.ConcurrencyConflict)
                {
                    await ReloadWorkspaceAfterConflictAsync(
                        _editTask.Id!.Value);
                }

                return;
            }

            var savedStatus =
                commandResult.CurrentState switch
                {
                    TaskExecutionState.Verifying =>
                        "Awaiting Verification",

                    TaskExecutionState.Completed =>
                        "Completed",

                    _ =>
                        "In Progress"
                };

            var savedEvent =
                new TaskProgressSavedEventArgs
                {
                    TaskId = commandResult.TaskId,
                    Progress = Convert.ToDouble(
                        commandResult.CurrentProgress ??
                        ToCommandDecimal(_editTask.Progress)),
                    Work = _editTask.Work ?? 0,
                    Status = savedStatus
                };

            await OnSaved.InvokeAsync(savedEvent);

            await ShowToastAsync(
                commandResult.CurrentState ==
                TaskExecutionState.Verifying
                    ? "Submitted for Verification"
                    : "Progress Recorded",
                commandResult.Message,
                "e-toast-success",
                "e-success toast-icons");

            await CloseAsync();
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // The component is being disposed.
        }
        catch (Exception ex)
        {
            _validationMessage =
                "The command could not be completed. No partial update was committed.";

            await ShowToastAsync(
                "Execution Command Failed",
                $"{_validationMessage} {ex.Message}",
                "e-toast-danger",
                "e-error toast-icons");
        }
        finally
        {
            _isSaving = false;

            await InvokeAsync(StateHasChanged);
        }
    }
    private static decimal ToCommandDecimal(double value)
    {
        if (double.IsNaN(value) ||
            double.IsInfinity(value))
        {
            throw new InvalidOperationException(
                "The submitted numeric value is invalid.");
        }

        return decimal.Round(
            Convert.ToDecimal(value),
            4,
            MidpointRounding.AwayFromZero);
    }

    private static string NormalizeCommandText(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    private static bool IsPolicyFailure(
        ProgressCommandResult result)
    {
        return result.Code is
            ExecutionResultCodes.ProgressPolicyFailed or
            ExecutionResultCodes.VerificationPolicyFailed or
            ExecutionResultCodes.InvalidState or
            ExecutionResultCodes.ParentTaskProtected;
    }

    private static string GetCommandFailureTitle(
        ProgressCommandResult result)
    {
        return result.Code switch
        {
            ExecutionResultCodes.ConcurrencyConflict =>
                "Task Changed",

            ExecutionResultCodes.ProgressPolicyFailed =>
                "Progress Policy Failed",

            ExecutionResultCodes.VerificationPolicyFailed =>
                "Verification Policy Failed",

            ExecutionResultCodes.AccessDenied =>
                "Access Denied",

            ExecutionResultCodes.InvalidState =>
                "Invalid Execution State",

            ExecutionResultCodes.TaskNotFound =>
                "Task Not Found",

            ExecutionResultCodes.ExecutionStateMissing =>
                "Execution State Missing",

            _ =>
                "Progress Command Failed"
        };
    }

    private static string BuildCommandFailureMessage(
        ProgressCommandResult result)
    {
        var blockingIssues = result.Issues
            .Where(issue => issue.IsBlocking)
            .Select(issue => issue.Message?.Trim())
            .Where(message =>
                !string.IsNullOrWhiteSpace(message))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

        if (blockingIssues.Length == 0)
            return result.Message;

        return $"{result.Message} {string.Join(" ", blockingIssues)}";
    }

    private async Task ReloadWorkspaceAfterConflictAsync(
        int taskId)
    {
        _loadedTaskId = null;
        _executionProjection = null;

        await LoadWorkspaceAsync(taskId);
    }
    private string? ValidateSave()
    {
        if (_executionProjection is null)
        {
            return "The task execution state has not been loaded.";
        }
        if (_executionProjection.Version <= 0)
        {
            return "The task execution-state version is invalid.";
        }
        if (_executionProjection.State !=TaskExecutionState.Executing)
        {
            return GetWorkspaceStateRestrictionMessage(
                       _executionProjection.State)
                   ?? "The task cannot receive progress in its current state.";
        }
        if (!_taskRights.CanUpdate)
            return "You do not have rights to update task progress.";

        if (!_editTask.Id.HasValue || _editTask.Id.Value <= 0)
            return "A valid task must be loaded before saving.";

        if (IsParentTask(_editTask.Id.Value))
            return "Roll-up tasks cannot be updated directly.";

        if (!HasAssignedResources)
            return "This task has no resource units assigned. Allocate a resource before recording progress.";

        if (_editTask.Progress is < 0 or > 100)
            return "Progress must be between 0% and 100%.";

        if (_editTask.Progress <= _originalTask.Progress)
        {
            return $"Progress must be greater than the currently recorded {_originalTask.Progress:0.##}%.";
        }

        if ((_editTask.Work ?? 0) < 0)
            return "Work hours cannot be negative.";

        if (!HasValidSchedule)
            return "The task schedule is invalid. The start date must not be after the finish date.";

        RefreshDependencyReadiness();
        var blockedDependency = _dependencies.FirstOrDefault(x => !x.IsReady);
        if (blockedDependency is not null)
        {
            return $"Task {blockedDependency.TaskId}: {blockedDependency.ReadinessMessage}.";
        }

        if (!ValidateDependencyDates(out var dependencyDateError))
            return dependencyDateError;

        return null;
    }

    private bool ValidateDependencyDates(out string message)
    {
        message = string.Empty;

        if (_invalidDependencyTokens.Count > 0)
        {
            message =
                $"Invalid predecessor definition(s): " +
                $"{string.Join(", ", _invalidDependencyTokens)}.";

            return false;
        }

        if (!_editTask.StartDate.HasValue ||
            !_editTask.EndDate.HasValue)
        {
            message =
                "Task dates are required for dependency validation.";

            return false;
        }

        var selectedStart =_editTask.StartDate.Value.Date;
        var selectedEnd =_editTask.EndDate.Value.Date;
        foreach (var dependency in _dependencies)
        {
            var predecessor = _allTasks.FirstOrDefault(task => task.Id == dependency.TaskId);
            if (predecessor is null)
            {
                message =
                    $"Predecessor task {dependency.TaskId} " +
                    "could not be found.";

                return false;
            }

            if (!predecessor.StartDate.HasValue ||
                !predecessor.EndDate.HasValue)
            {
                message =
                    $"Predecessor task {dependency.TaskId} " +
                    "does not have valid schedule dates.";

                return false;
            }

            var predecessorStart =predecessor.StartDate.Value.Date;
            var predecessorEnd =predecessor.EndDate.Value.Date;
            var isValid = dependency.Code switch
            {
                "FS" =>(selectedStart -predecessorEnd.AddDays(1)).Days ==dependency.Offset,
                "SS" =>(selectedStart -predecessorStart).Days ==dependency.Offset,
                "FF" =>(selectedEnd -predecessorEnd).Days ==dependency.Offset,
                "SF" =>(predecessorStart -selectedEnd.AddDays(1)).Days ==dependency.Offset,
                _ =>
                    false
            };

            if (isValid)
                continue;

            message =
                $"Task dates do not satisfy the " +
                $"{dependency.Type} dependency on task " +
                $"{dependency.TaskId} with offset " +
                $"{FormatOffset(dependency.Offset)}.";

            return false;
        }

        return true;
    }
    //private async Task UpdateAncestorsAsync(int childTaskId,CancellationToken cancellationToken)
    //{
    //    var parentIdText = await Repository.GetParentIdAsync(
    //        childTaskId.ToString(CultureInfo.InvariantCulture),
    //        cancellationToken);

    //    if (!int.TryParse(parentIdText, out var parentId) || parentId <= 0)
    //        return;

    //    var childTasks = await Repository.GetChildTasksAsync(
    //        parentId.ToString(CultureInfo.InvariantCulture),
    //        cancellationToken);

    //    if (childTasks.Count == 0)
    //        return;

    //    var parentTask = await Repository.GetTaskAsync(parentId, cancellationToken)
    //        ?? new TaskInfModel { Id = parentId };

    //    var datedChildren = childTasks
    //        .Where(x => x.StartDate.HasValue && x.EndDate.HasValue)
    //        .ToList();

    //    var totalDuration = childTasks.Sum(x => Math.Max(0, x.Duration ?? 0));
    //    var weightedProgress = totalDuration <= 0
    //        ? childTasks.Average(x => Math.Clamp(x.Progress, 0, 100))
    //        : childTasks.Sum(x => Math.Clamp(x.Progress, 0, 100) * Math.Max(0, x.Duration ?? 0)) /
    //          totalDuration;

    //    parentTask.Work = childTasks.Sum(x => Math.Max(0, x.Work ?? 0));
    //    parentTask.Progress = Math.Floor(weightedProgress);
    //    parentTask.Status = ResolveStatus(parentTask.Progress);

    //    if (datedChildren.Count > 0)
    //    {
    //        parentTask.StartDate = datedChildren.Min(x => x.StartDate!.Value.Date);
    //        parentTask.EndDate = datedChildren.Max(x => x.EndDate!.Value.Date);
    //        parentTask.Duration =
    //            (parentTask.EndDate.Value - parentTask.StartDate.Value).TotalDays + 1;
    //    }

    //    await Repository.UpdateTaskRollupAsync(parentTask, cancellationToken);

    //    var currentProjectProgress = await Repository.GetProjectProgressAsync(cancellationToken);
    //    await Repository.InsertTaskProgressTimestampAsync(
    //        parentTask,
    //        currentProjectProgress,
    //        cancellationToken);

    //    await UpdateAncestorsAsync(parentId, cancellationToken);
    //}

    private void MoveNext()
    {
        if (_activeStep < ReviewStep)
            _activeStep++;
    }

    private void MoveBack()
    {
        if (_activeStep > GeneralStep)
            _activeStep--;
    }

    private async Task CloseAsync()
    {
        if (_isSaving)
            return;
        _dialogVisible = false;
        ResetWorkspaceState();
        await VisibleChanged.InvokeAsync(false);
    }

    private bool IsParentTask(int taskId) =>
        _allTasks.Any(x =>
            int.TryParse(x.ParentId, out var parentId) && parentId == taskId);


    private static string ResolveProposedStatus(double progress,TaskExecutionState? currentState)
    {
        if (currentState == TaskExecutionState.Completed)
            return "Completed";

        if (currentState == TaskExecutionState.Verifying ||
            progress >= 100)
        {
            return "Awaiting Verification";
        }

        if (currentState == TaskExecutionState.Executing ||
            progress > 0)
        {
            return "In Progress";
        }

        return "Not Started";
    }

    private static string MapDependencyName(string code) => code switch
    {
        "SS" => "Start-to-Start",
        "FF" => "Finish-to-Finish",
        "SF" => "Start-to-Finish",
        _ => "Finish-to-Start"
    };

    private static string GetInitials(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return "NA";

        var parts = value.Split(
            ' ',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
            return parts[0].Length > 1
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();

        return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    private static string FormatDate(DateTime? value) =>
        value.HasValue ? value.Value.ToString("dd MMM yyyy") : "—";

    private static string FormatMoney(double value) =>
        $"Ksh {Math.Max(0, value):N2}";

    private static string FormatUnits(double value) =>
        $"{Math.Max(0, value):N2}%";

    private static string FormatOffset(int offset) => offset switch
    {
        > 0 => $"+{offset} day(s)",
        < 0 => $"{offset} day(s)",
        _ => "0 days"
    };

    private static string DisplayText(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    private static string GetProgressStyle(double progress) =>
        $"width:{Math.Clamp(progress, 0, 100).ToString("0.##", CultureInfo.InvariantCulture)}%;";

    private static string GetRingStyle(double progress) =>
        $"--workspace-progress:{Math.Clamp(progress, 0, 100).ToString("0.##", CultureInfo.InvariantCulture)};";

    private static string GetStatusClass(string? status)
    {
        var normalized =
            status?.Trim().ToLowerInvariant()
            ?? string.Empty;

        return normalized switch
        {
            "completed" =>
                "workspace-status completed",

            "awaiting verification" =>
                "workspace-status verifying",

            "in progress" =>
                "workspace-status in-progress",

            _ =>
                "workspace-status not-started"
        };
    }

    private static string GetReadinessClass(bool passed) =>
        passed ? "validation-result passed" : "validation-result blocked";

    //private string GetPrimaryButtonText() =>
    //    IsLastStep ? "Confirm Progress Update" : "Save & Next";
    private string GetPrimaryButtonText()
    {
        if (!IsLastStep)
            return "Save & Next";
        return IsCompletionSubmission ? "Submit for Verification" : "Confirm Progress Update";
    }
    private async Task HandlePrimaryActionAsync()
    {
        if (IsLastStep)
        {
            await SaveAsync();
            return;
        }

        MoveNext();
    }

    private async Task ShowToastAsync(
        string title,
        string content,
        string cssClass,
        string icon)
    {
        if (_workspaceToast is null)
            return;

        await _workspaceToast.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass,
            Icon = icon
        });
    }

    public async ValueTask DisposeAsync()
    {
        if (!_disposeCts.IsCancellationRequested)
            await _disposeCts.CancelAsync();

        _disposeCts.Dispose();
    }

}
