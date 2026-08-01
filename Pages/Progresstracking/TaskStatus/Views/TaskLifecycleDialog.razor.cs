using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Pages.Progresstracking.TaskStatus.Models;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Views;

public partial class TaskLifecycleDialog : IAsyncDisposable
{
    [Inject]
    private ITaskLifecycleCommandService LifecycleService { get; set; } = default!;

    [Inject]
    private ITaskReopenWorkflowService ReopenWorkflowService { get; set; } = default!;

    [Parameter] public bool Visible { get; set; }
    [Parameter] public EventCallback<bool> VisibleChanged { get; set; }
    [Parameter] public int TaskId { get; set; }
    [Parameter] public string TaskName { get; set; } = string.Empty;
    [Parameter] public TaskExecutionState CurrentState { get; set; }
    [Parameter] public TaskExecutionPhase? CurrentPhase { get; set; }
    [Parameter] public long ExpectedVersion { get; set; }
    [Parameter] public decimal Progress { get; set; }
    [Parameter] public decimal Work { get; set; }
    [Parameter] public decimal Duration { get; set; }
    [Parameter] public int AssignedResourceCount { get; set; }
    [Parameter] public int DependencyCount { get; set; }
    [Parameter] public DateTime? StartDate { get; set; }
    [Parameter] public DateTime? EndDate { get; set; }
    [Parameter] public bool IsDelayed { get; set; }

    [Parameter]
    public EventCallback<TaskLifecycleChangedEventArgs> OnCompleted { get; set; }

    private readonly CancellationTokenSource _disposeCts = new();
    private SfToast? _toast;
    private bool _internalVisible;
    private bool _isSubmitting;
    private bool _showImpactPreview;
    private LifecycleWorkspaceTab _activeTab = LifecycleWorkspaceTab.Overview;
    private string _selectedAction = string.Empty;
    private string _reasonCode = string.Empty;
    private string _comment = string.Empty;
    private string _impactStatement = string.Empty;
    private string _severity = "Medium";
    private string _ownerUserId = string.Empty;
    private DateTime? _expectedResolutionAtUtc;
    private decimal _targetProgress;
    private string _validationMessage = string.Empty;

    private static IReadOnlyList<LifecycleTabOption> LifecycleTabs { get; } =
    [
        new("▦", "Overview", LifecycleWorkspaceTab.Overview),
        new("↯", "Pause / Resume", LifecycleWorkspaceTab.PauseResume),
        new("◆", "Block / Unblock", LifecycleWorkspaceTab.BlockUnblock),
        new("×", "Cancel / Restore", LifecycleWorkspaceTab.CancelRestore),
        new("↻", "Reopen Request", LifecycleWorkspaceTab.Reopen)
    ];

    private static IReadOnlyList<LifecycleActionOption> AllLifecycleActions { get; } =
    [
        new("Pause Task", "Pause", "Temporarily pause execution", "Ⅱ", "orange"),
        new("Resume Task", "Resume", "Continue paused execution", "▶", "blue"),
        new("Block Task", "Block", "Prevent progress because of an issue", "!", "red"),
        new("Unblock Task", "Unblock", "Resolve the blocker and continue", "✓", "green"),
        new("Cancel Task", "Cancel", "Cancel the task under governance", "×", "red"),
        new("Restore Task", "Restore", "Restore a previously cancelled task", "↻", "purple"),
        new("Request Reopen", "Reopen", "Return verified completed work to execution", "◆", "purple")
    ];

    private static IReadOnlyList<LifecycleActionOption> SeverityOptions { get; } =
    [
        new("Low", "Low", string.Empty, string.Empty, string.Empty),
        new("Medium", "Medium", string.Empty, string.Empty, string.Empty),
        new("High", "High", string.Empty, string.Empty, string.Empty),
        new("Critical", "Critical", string.Empty, string.Empty, string.Empty)
    ];

    private TaskExecutionPhase ResolvedPhase =>
        CurrentPhase ?? CurrentState switch
        {
            TaskExecutionState.Draft or
            TaskExecutionState.Planned => TaskExecutionPhase.Planning,
            TaskExecutionState.Prepared => TaskExecutionPhase.Readiness,
            TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked => TaskExecutionPhase.Delivery,
            TaskExecutionState.Verifying => TaskExecutionPhase.Verification,
            TaskExecutionState.Completed or
            TaskExecutionState.Cancelled => TaskExecutionPhase.Closure,
            _ => TaskExecutionPhase.Delivery
        };

    private IReadOnlyList<LifecycleActionOption> AvailableActions =>
        CurrentState switch
        {
            TaskExecutionState.Prepared =>
            [
                FindAction("Cancel")
            ],
            TaskExecutionState.Executing =>
            [
                FindAction("Pause"),
                FindAction("Block"),
                FindAction("Cancel")
            ],
            TaskExecutionState.Paused =>
            [
                FindAction("Resume"),
                FindAction("Block"),
                FindAction("Cancel")
            ],
            TaskExecutionState.Blocked =>
            [
                FindAction("Unblock"),
                FindAction("Cancel")
            ],
            TaskExecutionState.Verifying =>
            [
                FindAction("Cancel")
            ],
            TaskExecutionState.Cancelled =>
            [
                FindAction("Restore")
            ],
            TaskExecutionState.Completed =>
            [
                FindAction("Reopen")
            ],
            _ => Array.Empty<LifecycleActionOption>()
        };

    private IReadOnlyList<LifecycleActionOption> CurrentWorkspaceActions =>
        _activeTab switch
        {
            LifecycleWorkspaceTab.PauseResume =>
            [
                FindAction("Pause"),
                FindAction("Resume")
            ],
            LifecycleWorkspaceTab.BlockUnblock =>
            [
                FindAction("Block"),
                FindAction("Unblock")
            ],
            LifecycleWorkspaceTab.CancelRestore =>
            [
                FindAction("Cancel"),
                FindAction("Restore")
            ],
            LifecycleWorkspaceTab.Reopen =>
            [
                FindAction("Reopen")
            ],
            _ => Array.Empty<LifecycleActionOption>()
        };

    private IReadOnlyList<LifecycleActionOption> ReasonOptions =>
        _selectedAction switch
        {
            "Pause" => ToOptions(TaskLifecycleReasonCodes.Pause.All),
            "Block" => ToOptions(TaskLifecycleReasonCodes.Block.All),
            "Cancel" => ToOptions(TaskLifecycleReasonCodes.Cancel.All),
            "Reopen" => ToOptions(TaskLifecycleReasonCodes.Reopen.All),
            _ => Array.Empty<LifecycleActionOption>()
        };

    private IReadOnlyList<LifecycleGuidanceItem> ActiveGuidance =>
        BuildActiveGuidance();

    private bool RequiresReasonCode =>
        _selectedAction is "Pause" or "Block" or "Cancel" or "Reopen";

    private bool IsBlock => _selectedAction == "Block";
    private bool IsCancel => _selectedAction == "Cancel";
    private bool IsRestore => _selectedAction == "Restore";
    private bool IsReopen => _selectedAction == "Reopen";

    private bool CanSubmitAction =>
        !_isSubmitting &&
        _activeTab != LifecycleWorkspaceTab.Overview &&
        !string.IsNullOrWhiteSpace(_selectedAction) &&
        IsActionAvailable(_selectedAction);

    private string CommentLabel =>
        _selectedAction switch
        {
            "Unblock" => "Resolution Summary",
            "Reopen" => "Reopen Reason",
            "Cancel" => "Cancellation Justification",
            "Block" => "Blocker Description",
            "Pause" => "Detailed Pause Reason",
            "Resume" => "Resume Comment",
            "Restore" => "Restoration Justification",
            _ => "Command Comment"
        };

    private string CommentPlaceholder =>
        _selectedAction switch
        {
            "Unblock" => "Explain how the blocking condition was resolved",
            "Reopen" => "Explain why verified completed work must return to execution",
            "Cancel" => "Explain why the task must be cancelled",
            "Block" => "Describe the blocker, its cause and required resolution",
            "Pause" => "Explain why execution must pause and the expected recovery path",
            "Resume" => "Confirm why execution can safely continue",
            "Restore" => "Explain why the cancelled task should return to execution",
            _ => "Provide an auditable command comment"
        };

    private string SubmitButtonText =>
        _selectedAction == "Reopen"
            ? "Submit Reopen Request"
            : "Submit Action";

    private string ActiveWorkspaceTitle =>
        _activeTab switch
        {
            LifecycleWorkspaceTab.PauseResume => "Pause / Resume Control",
            LifecycleWorkspaceTab.BlockUnblock => "Block / Unblock Control",
            LifecycleWorkspaceTab.CancelRestore => "Cancel / Restore Control",
            LifecycleWorkspaceTab.Reopen => "Task Reopen Request",
            _ => "Task Lifecycle Control"
        };

    private string ActiveWorkspaceDescription =>
        _activeTab switch
        {
            LifecycleWorkspaceTab.PauseResume =>
                "Temporarily stop or safely continue task execution while preserving progress and audit history.",
            LifecycleWorkspaceTab.BlockUnblock =>
                "Capture an execution blocker or confirm that a blocking condition has been resolved.",
            LifecycleWorkspaceTab.CancelRestore =>
                "Cancel an active task or restore a previously cancelled task under controlled governance.",
            LifecycleWorkspaceTab.Reopen =>
                "Submit verified completed work into the configured reopen approval workflow.",
            _ =>
                "Review task state, execution intelligence and all currently eligible controlled actions."
        };

    private string SchedulePositionText =>
        IsDelayed
            ? "Delayed"
            : EndDate.HasValue && EndDate.Value.Date < DateTime.Today && Progress < 100m
                ? "Past Finish"
                : "On Track";

    private string ImpactScheduleText =>
        _selectedAction switch
        {
            "Pause" => "Execution window preserved",
            "Resume" => "Delivery continues",
            "Block" => "Schedule exposure created",
            "Unblock" => "Delivery can continue",
            "Cancel" => "Remaining delivery frozen",
            "Restore" => "Delivery window reopened",
            "Reopen" => "Completed work returns to delivery",
            _ => "No action selected"
        };

    private string ImpactExecutionText =>
        _selectedAction switch
        {
            "Pause" => "Executing → Paused",
            "Resume" => "Paused → Executing",
            "Block" => $"{CurrentState} → Blocked",
            "Unblock" => "Blocked → Previous operational state",
            "Cancel" => $"{CurrentState} → Cancelled",
            "Restore" => "Cancelled → Prepared / Executing",
            "Reopen" => "Completed → Approval workflow",
            _ => "No state transition"
        };

    private string ImpactPreviewTitle =>
        string.IsNullOrWhiteSpace(_selectedAction)
            ? "No action selected"
            : $"{DisplayAction(_selectedAction)} impact";

    private string ImpactPreviewMessage =>
        _selectedAction switch
        {
            "Pause" =>
                "The task keeps its current progress and work. Execution moves to Paused and can only continue through Resume.",
            "Resume" =>
                "Readiness and dependency policy are re-evaluated before the task returns to live delivery.",
            "Block" =>
                "The current operational state is preserved for controlled recovery. The blocker reason, owner and resolution target are audited.",
            "Unblock" =>
                "The blocker is closed and the task returns to its stored operational state after readiness validation.",
            "Cancel" =>
                "Execution is cancelled and reporting reflects the cancelled state until an authorized restore command is accepted.",
            "Restore" =>
                "The cancelled task returns to execution using the selected target progress and triggers roll-up recalculation.",
            "Reopen" =>
                "The task remains completed while the reopen request moves through the configured approval workflow.",
            _ =>
                "Select a controlled action to preview its execution, schedule and governance impact."
        };

    protected override Task OnParametersSetAsync()
    {
        if (Visible != _internalVisible)
        {
            _internalVisible = Visible;

            if (_internalVisible)
                ResetWorkspace();
        }

        return Task.CompletedTask;
    }

    private async Task HandleDialogVisibleChangedAsync(bool visible)
    {
        _internalVisible = visible;

        if (!visible && Visible)
            await VisibleChanged.InvokeAsync(false);
    }

    private async Task CloseAsync()
    {
        if (_isSubmitting)
            return;

        _internalVisible = false;
        await VisibleChanged.InvokeAsync(false);
    }

    private void SelectTab(LifecycleWorkspaceTab tab)
    {
        _activeTab = tab;
        _showImpactPreview = false;
        _validationMessage = string.Empty;

        if (tab == LifecycleWorkspaceTab.Overview)
        {
            _selectedAction = string.Empty;
            return;
        }

        _selectedAction = CurrentWorkspaceActions
            .FirstOrDefault(action => IsActionAvailable(action.Value))?
            .Value ?? string.Empty;

        ResetActionFields(keepSelectedAction: true);
    }

    private void OpenAction(string action)
    {
        if (!IsActionAvailable(action))
            return;

        _activeTab = ResolveTabForAction(action);
        SelectAction(action);
    }

    private void SelectAction(string action)
    {
        if (!IsActionAvailable(action))
            return;

        _selectedAction = action;
        ResetActionFields(keepSelectedAction: true);
    }

    private Task PreviewImpactAsync()
    {
        if (string.IsNullOrWhiteSpace(_selectedAction))
            return Task.CompletedTask;

        _showImpactPreview = true;
        return InvokeAsync(StateHasChanged);
    }

    private async Task SubmitAsync()
    {
        if (_isSubmitting || !CanSubmitAction)
            return;

        var validation = ValidateForm();

        if (!string.IsNullOrWhiteSpace(validation))
        {
            _validationMessage = validation;

            await ShowToastAsync(
                "Validation",
                validation,
                "e-toast-warning");
            return;
        }

        try
        {
            _isSubmitting = true;
            _validationMessage = string.Empty;

            if (string.Equals(
                    _selectedAction,
                    "Reopen",
                    StringComparison.Ordinal))
            {
                var reopenCommandId = Guid.NewGuid();

                var reopenResult = await ReopenWorkflowService.SubmitAsync(
                    new SubmitTaskReopenRequestCommand
                    {
                        CommandId = reopenCommandId,
                        CorrelationId = reopenCommandId,
                        TaskId = TaskId,
                        ExpectedVersion = ExpectedVersion,
                        TargetProgress = _targetProgress,
                        ReasonCode = _reasonCode,
                        Reason = _comment.Trim(),
                        ImpactStatement = _impactStatement.Trim(),
                        Source = "TaskStatus.TaskLifecycleDialog"
                    },
                    _disposeCts.Token);

                if (!reopenResult.Succeeded)
                {
                    await ShowToastAsync(
                        "Reopen Request Failed",
                        reopenResult.Message,
                        "e-toast-danger");
                    return;
                }

                await FinishAsync(
                    reopenResult.Message,
                    reopenResult.CurrentExecutionVersion ?? ExpectedVersion,
                    CurrentState);
                return;
            }

            var lifecycleCommandId = Guid.NewGuid();
            var lifecycleResult = await ExecuteLifecycleCommandAsync(
                lifecycleCommandId);

            if (!lifecycleResult.Succeeded)
            {
                var details = lifecycleResult.Issues.Count == 0
                    ? lifecycleResult.Message
                    : $"{lifecycleResult.Message} " +
                      string.Join(
                          " ",
                          lifecycleResult.Issues
                              .Select(issue => issue.Message)
                              .Where(message =>
                                  !string.IsNullOrWhiteSpace(message)));

                await ShowToastAsync(
                    "Command Not Applied",
                    details,
                    "e-toast-danger");
                return;
            }

            await FinishAsync(
                lifecycleResult.Message,
                lifecycleResult.CurrentVersion ?? ExpectedVersion,
                lifecycleResult.CurrentState ?? CurrentState);
        }
        catch (OperationCanceledException) when (_disposeCts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            if (!_isDisposed && _internalVisible)
            {
                await ShowToastAsync(
                    "Command Failed",
                    ex.Message,
                    "e-toast-danger");
            }
        }
        finally
        {
            _isSubmitting = false;

            if (!_isDisposed && _internalVisible)
                await InvokeAsync(StateHasChanged);
        }
    }

    private Task<TaskLifecycleCommandResult> ExecuteLifecycleCommandAsync(
        Guid commandId) =>
        _selectedAction switch
        {
            "Pause" => LifecycleService.PauseAsync(
                new PauseTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    ReasonCode = _reasonCode,
                    Comment = _comment.Trim(),
                    ExpectedResumeAtUtc = NormalizePickerUtc(
                        _expectedResolutionAtUtc),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            "Resume" => LifecycleService.ResumeAsync(
                new ResumeTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    Comment = _comment.Trim(),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            "Block" => LifecycleService.BlockAsync(
                new BlockTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    ReasonCode = _reasonCode,
                    Severity = _severity,
                    Description = _comment.Trim(),
                    OwnerUserId = string.IsNullOrWhiteSpace(_ownerUserId)
                        ? null
                        : _ownerUserId.Trim(),
                    ExpectedResolutionAtUtc = NormalizePickerUtc(
                        _expectedResolutionAtUtc),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            "Unblock" => LifecycleService.UnblockAsync(
                new UnblockTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    ResolutionComment = _comment.Trim(),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            "Cancel" => LifecycleService.CancelAsync(
                new CancelTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    ReasonCode = _reasonCode,
                    Justification = _comment.Trim(),
                    ImpactStatement = _impactStatement.Trim(),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            "Restore" => LifecycleService.RestoreCancelledAsync(
                new RestoreCancelledTaskCommand
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    TaskId = TaskId,
                    ExpectedVersion = ExpectedVersion,
                    TargetProgress = _targetProgress,
                    Justification = _comment.Trim(),
                    Source = "TaskStatus.TaskLifecycleDialog"
                },
                _disposeCts.Token),

            _ => Task.FromResult(
                new TaskLifecycleCommandResult
                {
                    CommandId = commandId,
                    CorrelationId = commandId,
                    Succeeded = false,
                    Code = ExecutionResultCodes.InvalidCommand,
                    Message = "Select a supported lifecycle command.",
                    TaskId = TaskId
                })
        };
    private bool _isDisposed;
    private async Task FinishAsync(string message, long version, TaskExecutionState state)
    {
        var args = new TaskLifecycleChangedEventArgs
        {
            TaskId = TaskId,
            ExecutionVersion = version,
            State = state,
            Message = message
        };

        _internalVisible = false;

        if (VisibleChanged.HasDelegate)
            await VisibleChanged.InvokeAsync(false);

        if (!_isDisposed && OnCompleted.HasDelegate)
            await OnCompleted.InvokeAsync(args);
    }

    private string? ValidateForm()
    {
        if (string.IsNullOrWhiteSpace(_selectedAction))
            return "Select a lifecycle command.";

        if (!IsActionAvailable(_selectedAction))
            return "The selected action is not valid for the current task state.";

        if (RequiresReasonCode && string.IsNullOrWhiteSpace(_reasonCode))
            return "Select a controlled reason.";

        if (_comment.Trim().Length < 5)
            return "Provide a comment of at least 5 characters.";

        if ((IsCancel || IsReopen) &&
            _impactStatement.Trim().Length < 5)
        {
            return "Provide an impact statement of at least 5 characters.";
        }

        if ((IsRestore || IsReopen) &&
            _targetProgress is < 0m or >= 100m)
        {
            return "Target progress must be between 0% and less than 100%.";
        }

        if (_expectedResolutionAtUtc.HasValue &&
            _expectedResolutionAtUtc.Value <= DateTime.Now)
        {
            return "The expected resume or resolution time must be in the future.";
        }

        return null;
    }

    private void ResetWorkspace()
    {
        _activeTab = LifecycleWorkspaceTab.Overview;
        _selectedAction = string.Empty;
        _showImpactPreview = false;
        ResetActionFields(keepSelectedAction: false);
    }

    private void ResetActionFields(bool keepSelectedAction)
    {
        if (!keepSelectedAction)
            _selectedAction = string.Empty;

        _reasonCode = string.Empty;
        _comment = string.Empty;
        _impactStatement = string.Empty;
        _severity = "Medium";
        _ownerUserId = string.Empty;
        _expectedResolutionAtUtc = null;
        _targetProgress = CurrentState == TaskExecutionState.Completed
            ? Math.Clamp(Progress > 0m ? Progress - 5m : 95m, 0m, 99.9999m)
            : Math.Clamp(Progress, 0m, 99.9999m);
        _validationMessage = string.Empty;
        _showImpactPreview = false;
    }

    private bool IsActionAvailable(string action) =>
        AvailableActions.Any(item =>
            string.Equals(
                item.Value,
                action,
                StringComparison.Ordinal));

    private string GetTabCss(LifecycleWorkspaceTab tab) =>
        tab == _activeTab ? "active" : string.Empty;

    private string GetCatalogueCardCss(string action) =>
        IsActionAvailable(action)
            ? "eligible"
            : "restricted";

    private string GetActionCardCss(string action)
    {
        var css = IsActionAvailable(action)
            ? "eligible"
            : "restricted";

        if (string.Equals(
                _selectedAction,
                action,
                StringComparison.Ordinal))
        {
            css += " selected";
        }

        return css;
    }

    private static LifecycleWorkspaceTab ResolveTabForAction(string action) =>
        action switch
        {
            "Pause" or "Resume" => LifecycleWorkspaceTab.PauseResume,
            "Block" or "Unblock" => LifecycleWorkspaceTab.BlockUnblock,
            "Cancel" or "Restore" => LifecycleWorkspaceTab.CancelRestore,
            "Reopen" => LifecycleWorkspaceTab.Reopen,
            _ => LifecycleWorkspaceTab.Overview
        };

    private IReadOnlyList<LifecycleGuidanceItem> BuildActiveGuidance() =>
        _activeTab switch
        {
            LifecycleWorkspaceTab.PauseResume =>
            [
                new("◇", "Business Rule", "Pausing preserves progress and work while stopping live execution."),
                new("◆", "Who Can Act", "Users must hold the configured task lifecycle permission."),
                new("✓", "Readiness", "Resume re-evaluates active assignments and predecessor policy."),
                new("▣", "Audit Behavior", "Pause and resume decisions are written to immutable history.")
            ],
            LifecycleWorkspaceTab.BlockUnblock =>
            [
                new("!", "Blocker Control", "A block captures reason, severity, owner and resolution target."),
                new("↗", "Operational State", "The previous operational state is retained for safe recovery."),
                new("✓", "Unblock Readiness", "Dependencies and active assignments are validated before delivery resumes."),
                new("▣", "Audit Behavior", "Block and resolution evidence remain visible in execution history.")
            ],
            LifecycleWorkspaceTab.CancelRestore =>
            [
                new("×", "Cancellation", "Cancellation freezes active execution and reporting under a controlled state."),
                new("↻", "Restoration", "Restore uses target progress and recalculates parent and project roll-ups."),
                new("◆", "Authorization", "Cancellation and restoration require the configured approval right."),
                new("▣", "Audit Behavior", "Before and after state, phase, progress and version are recorded.")
            ],
            LifecycleWorkspaceTab.Reopen =>
            [
                new("◆", "Approval Gated", "A completed task is not reopened immediately; it enters workflow approval."),
                new("↘", "Target Progress", "The requested progress defines the controlled return point for execution."),
                new("◇", "Impact Statement", "The requester must explain schedule, resource and reporting impact."),
                new("▣", "Audit Behavior", "Submission, advancement, rejection and final reopen remain traceable.")
            ],
            _ => Array.Empty<LifecycleGuidanceItem>()
        };

    private static LifecycleActionOption FindAction(string value) =>
        AllLifecycleActions.Single(action =>
            string.Equals(
                action.Value,
                value,
                StringComparison.Ordinal));

    private static string DisplayAction(string? action) =>
        string.IsNullOrWhiteSpace(action)
            ? "—"
            : FindAction(action).Text;

    private static string GetStateCaption(TaskExecutionState state) =>
        state switch
        {
            TaskExecutionState.Draft => "Draft execution definition",
            TaskExecutionState.Planned => "Planned and awaiting readiness",
            TaskExecutionState.Prepared => "Prepared for controlled start",
            TaskExecutionState.Executing => "Active live delivery",
            TaskExecutionState.Paused => "Execution temporarily paused",
            TaskExecutionState.Blocked => "Execution blocked by a recorded issue",
            TaskExecutionState.Verifying => "Completion is awaiting verification",
            TaskExecutionState.Completed => "Verified completion closed",
            TaskExecutionState.Cancelled => "Execution cancelled under governance",
            _ => state.ToString()
        };

    private string FormatScheduleWindow()
    {
        if (!StartDate.HasValue && !EndDate.HasValue)
            return "Schedule dates not supplied";

        var start = StartDate.HasValue
            ? StartDate.Value.ToString("dd MMM yyyy")
            : "—";
        var end = EndDate.HasValue
            ? EndDate.Value.ToString("dd MMM yyyy")
            : "—";

        return $"{start} → {end}";
    }

    private static string GetProgressRingStyle(decimal progress) =>
        $"--lifecycle-progress:{Math.Clamp(progress, 0m, 100m):0.##};";

    private static DateTime? NormalizePickerUtc(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        if (value.Value.Kind == DateTimeKind.Utc)
            return value.Value;

        if (value.Value.Kind == DateTimeKind.Local)
            return value.Value.ToUniversalTime();

        return DateTime.SpecifyKind(
                value.Value,
                DateTimeKind.Local)
            .ToUniversalTime();
    }

    private static IReadOnlyList<LifecycleActionOption> ToOptions(
        IEnumerable<string> values) =>
        values
            .OrderBy(value => value)
            .Select(value =>
                new LifecycleActionOption(
                    ToWords(value),
                    value,
                    string.Empty,
                    string.Empty,
                    string.Empty))
            .ToArray();

    private static string ToWords(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return value;

        var characters = new List<char>(value.Length + 8);

        for (var index = 0; index < value.Length; index++)
        {
            var current = value[index];

            if (index > 0 &&
                char.IsUpper(current) &&
                !char.IsUpper(value[index - 1]))
            {
                characters.Add(' ');
            }

            characters.Add(current);
        }

        return new string(characters.ToArray());
    }

    private async Task ShowToastAsync(string title, string content, string cssClass)
    {
        if (_isDisposed || !_internalVisible || _toast is null)
            return;

        try
        {
            await _toast.ShowAsync(
                new ToastModel
                {
                    Title = title,
                    Content = content,
                    CssClass = cssClass,
                    ShowCloseButton = true
                });
        }
        catch (ObjectDisposedException) when (_isDisposed)
        {
        }
    }
    public async ValueTask DisposeAsync()
    {
        if (_isDisposed)
            return;

        _isDisposed = true;
        _toast = null;

        if (!_disposeCts.IsCancellationRequested)
            await _disposeCts.CancelAsync();

        _disposeCts.Dispose();
    }

    private enum LifecycleWorkspaceTab
    {
        Overview,
        PauseResume,
        BlockUnblock,
        CancelRestore,
        Reopen
    }

    private sealed record LifecycleTabOption(
        string Icon,
        string Text,
        LifecycleWorkspaceTab Value);

    private sealed record LifecycleActionOption(
        string Text,
        string Value,
        string Description,
        string Icon,
        string ColorClass);

    private sealed record LifecycleGuidanceItem(
        string Icon,
        string Title,
        string Description);
}
