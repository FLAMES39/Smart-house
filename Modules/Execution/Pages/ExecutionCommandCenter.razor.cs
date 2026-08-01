using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Application.Services;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Security;
using Syncfusion.Blazor.Grids;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class ExecutionCommandCenterBase
    : ComponentBase, IAsyncDisposable
{
    private readonly CancellationTokenSource _disposeCts = new();

    private bool _disposed;
    private bool _realtimeSubscribed;

    [Inject]
    protected IStage12TaskWorkspaceGateway Gateway { get; set; } =
        default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService
    {
        get;
        set;
    } = default!;

    [Inject]
    protected ITaskExecutionService ExecutionService { get; set; } =
        default!;

    [Inject]
    protected ITaskProgressCommandService ProgressService
    {
        get;
        set;
    } = default!;

    [Inject]
    protected ITaskLifecycleCommandService LifecycleService
    {
        get;
        set;
    } = default!;

    [Inject]
    protected IStage12RealtimeCoordinator Realtime { get; set; } =
        default!;

    protected WorkspaceLoadState LoadState { get; set; } =
        WorkspaceLoadState.Loading;

    protected WorkspaceError? Error { get; set; }

    protected IReadOnlyList<Stage12TaskRow> Rows { get; set; } =
        Array.Empty<Stage12TaskRow>();

    protected Stage12TaskRow? Selected { get; set; }

    protected ExecutionWorkspaceAccess Access { get; set; } =
        new();

    protected IReadOnlyList<ExecutionValidationIssue> Issues
    {
        get;
        set;
    } = Array.Empty<ExecutionValidationIssue>();

    protected bool Busy { get; set; }

    protected bool CanRefresh =>
        !Busy &&
        !_disposed;

    protected bool CanStart =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Prepared
        };

    protected bool CanRecordProgress =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Executing
        };

    protected bool CanSubmitVerification =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Executing
        } &&
        Selected.Progress >= 100m;

    protected bool CanPause =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Executing
        };

    protected bool CanResume =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Paused
        };

    protected bool CanBlock =>
        CanMutate &&
        Selected is
        {
            IsParent: false
        } &&
        Selected.State is
            TaskExecutionState.Executing or
            TaskExecutionState.Paused;

    protected bool CanUnblock =>
        CanMutate &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Blocked
        };

    protected bool CanCancel =>
        Access.CanApproveProject &&
        !Busy &&
        !_disposed &&
        Selected is
        {
            IsParent: false
        } &&
        Selected.State != TaskExecutionState.Cancelled;

    protected bool CanRestore =>
        Access.CanApproveProject &&
        !Busy &&
        !_disposed &&
        Selected is
        {
            IsParent: false,
            State: TaskExecutionState.Cancelled
        };

    private bool CanMutate =>
        Access.CanMutateProject &&
        !Busy &&
        !_disposed &&
        Selected is not null;

    protected override async Task OnInitializedAsync()
    {
        await base.OnInitializedAsync();

        SubscribeToRealtime();

        try
        {
            await Realtime.StartAsync();

            ThrowIfDisposed();

            await ReloadAsync();
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // The component is being disposed.
        }
        catch (Exception ex)
        {
            SetWorkspaceError(
                "Execution workspace failed",
                ex.Message);
        }
    }

    protected async Task ReloadAsync()
    {
        if (_disposed ||
            _disposeCts.IsCancellationRequested)
        {
            return;
        }

        LoadState = WorkspaceLoadState.Loading;
        Error = null;
        Issues = Array.Empty<ExecutionValidationIssue>();

        await NotifyStateChangedAsync();

        try
        {
            Access = await AccessService.GetAsync();

            ThrowIfDisposed();

            if (!Access.CanReadWorkspace)
            {
                Rows = Array.Empty<Stage12TaskRow>();
                Selected = null;
                LoadState = WorkspaceLoadState.Unauthorized;

                await NotifyStateChangedAsync();
                return;
            }

            var previousSelection = Selected;

            var loadedRows =
                await Gateway.GetTasksAsync(
                    _disposeCts.Token);

            ThrowIfDisposed();

            Rows =
                loadedRows ??
                Array.Empty<Stage12TaskRow>();

            Selected = RestoreSelection(
                Rows,
                previousSelection);

            LoadState =
                Rows.Count == 0
                    ? WorkspaceLoadState.Empty
                    : WorkspaceLoadState.Ready;
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component disposal cancelled the operation.
        }
        catch (Exception ex)
        {
            Rows = Array.Empty<Stage12TaskRow>();
            Selected = null;

            SetWorkspaceError(
                "Execution workspace failed",
                ex.Message);
        }
        finally
        {
            await NotifyStateChangedAsync();
        }
    }

    protected void OnRowSelected(
        RowSelectEventArgs<Stage12TaskRow> args)
    {
        if (_disposed)
            return;

        Selected = args.Data;

        Error = null;
        Issues = Array.Empty<ExecutionValidationIssue>();
    }

    protected void OpenProgressDialog()
    {
        if (!CanRecordProgress)
            return;

        /*
         * The current Razor page does not yet contain a progress dialog.
         *
         * This method must be connected to a dialog that captures:
         *
         * - NewProgress
         * - Work
         * - Notes
         * - Comment
         *
         * The dialog must then call RecordProgressAsync(...)
         * below.
         */
    }

    protected Task RecordProgressAsync(
        decimal newProgress,
        decimal work,
        string? notes,
        string? comment)
    {
        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var validationError =
                    ValidateProgressInput(
                        row,
                        newProgress,
                        work);

                if (!string.IsNullOrWhiteSpace(
                        validationError))
                {
                    return CreateFailureFeedback(
                        "INVALID_PROGRESS",
                        validationError);
                }

                var commandId = Guid.NewGuid();

                var command =
                    new RecordTaskProgressCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        NewProgress = newProgress,
                        Work = work,
                        Notes = NormalizeOptionalText(notes),
                        Comment =
                            string.IsNullOrWhiteSpace(comment)
                                ? "Progress recorded from execution command center."
                                : comment.Trim(),
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await ProgressService.RecordProgressAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task StartSelectedAsync()
    {
        if (!CanStart)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new StartTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        Comment =
                            "Started from execution command center.",
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await ExecutionService.StartAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task SubmitSelectedForVerificationAsync()
    {
        if (!CanSubmitVerification)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new SubmitTaskForVerificationCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        Work = row.Work,
                        Notes = string.Empty,
                        Comment =
                            "Submitted from execution command center.",
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await ProgressService
                        .SubmitForVerificationAsync(
                            command,
                            cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task PauseSelectedAsync()
    {
        if (!CanPause)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new PauseTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        ReasonCode =
                            TaskLifecycleReasonCodes
                                .Pause
                                .ScheduleHold,
                        Comment =
                            "Paused from execution command center.",
                        ExpectedResumeAtUtc = null,
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService.PauseAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task ResumeSelectedAsync()
    {
        if (!CanResume)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new ResumeTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        Comment =
                            "Resumed from execution command center.",
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService.ResumeAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task BlockSelectedAsync()
    {
        if (!CanBlock)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new BlockTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        ReasonCode =
                            TaskLifecycleReasonCodes
                                .Block
                                .Technical,
                        Severity = "High",
                        Description =
                            "Task blocked from execution command center.",
                        OwnerUserId = null,
                        ExpectedResolutionAtUtc = null,
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService.BlockAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task UnblockSelectedAsync()
    {
        if (!CanUnblock)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new UnblockTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        ResolutionComment =
                            "Blocking issue has been resolved.",
                        EvidenceReference = null,
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService.UnblockAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task CancelSelectedAsync()
    {
        if (!CanCancel)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var command =
                    new CancelTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        ReasonCode =
                            TaskLifecycleReasonCodes
                                .Cancel
                                .Other,
                        Justification =
                            "Task cancellation approved from execution command center.",
                        ImpactStatement =
                            "The effect of cancelling this task was reviewed.",
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService.CancelAsync(
                        command,
                        cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    protected Task RestoreSelectedAsync()
    {
        if (!CanRestore)
            return Task.CompletedTask;

        return ExecuteCommandAsync(
            async (row, cancellationToken) =>
            {
                var commandId = Guid.NewGuid();

                var targetProgress =
                    Math.Clamp(
                        row.Progress,
                        0m,
                        99m);

                var command =
                    new RestoreCancelledTaskCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = row.TaskId,
                        ExpectedVersion = row.Version,
                        TargetProgress = targetProgress,
                        Justification =
                            "Task restoration approved from execution command center.",
                        Source =
                            Stage12Constants.SourceExecution
                    };

                var result =
                    await LifecycleService
                        .RestoreCancelledAsync(
                            command,
                            cancellationToken);

                return CommandFeedbackFactory.From(result);
            });
    }

    private async Task ExecuteCommandAsync(
        Func<
            Stage12TaskRow,
            CancellationToken,
            Task<CommandFeedback>> commandAction)
    {
        ArgumentNullException.ThrowIfNull(commandAction);

        if (_disposed ||
            _disposeCts.IsCancellationRequested ||
            Busy ||
            Selected is null)
        {
            return;
        }

        var selectedRow = Selected;

        Busy = true;
        Error = null;
        Issues = Array.Empty<ExecutionValidationIssue>();

        await NotifyStateChangedAsync();

        try
        {
            var feedback =
                await commandAction(
                    selectedRow,
                    _disposeCts.Token);

            ThrowIfDisposed();

            Issues =
                feedback.Issues ??
                Array.Empty<ExecutionValidationIssue>();

            if (!feedback.Succeeded)
            {
                SetWorkspaceError(
                    "Execution command was not completed",
                    BuildFeedbackMessage(feedback));

                return;
            }

            await ReloadAsync();
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component disposal cancelled the command.
        }
        catch (Exception ex)
        {
            SetWorkspaceError(
                "Execution command failed",
                ex.Message);
        }
        finally
        {
            Busy = false;

            await NotifyStateChangedAsync();
        }
    }

    private async Task OnRealtimeSignalAsync(
        Stage12RealtimeSignal signal)
    {
        if (_disposed ||
            _disposeCts.IsCancellationRequested)
        {
            return;
        }

        if (!ShouldHandleRealtimeSignal(signal))
            return;

        try
        {
            await InvokeAsync(ReloadAsync);
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // Component is closing.
        }
        catch (Exception ex)
        {
            SetWorkspaceError(
                "Realtime refresh failed",
                ex.Message);

            await NotifyStateChangedAsync();
        }
    }

    private bool ShouldHandleRealtimeSignal(
        Stage12RealtimeSignal signal)
    {
        if (signal is null)
            return false;

        if (string.IsNullOrWhiteSpace(
                signal.ProjectCode))
        {
            return true;
        }

        if (string.IsNullOrWhiteSpace(
                Access.ProjectCode))
        {
            return true;
        }

        return string.Equals(
            signal.ProjectCode.Trim(),
            Access.ProjectCode.Trim(),
            StringComparison.OrdinalIgnoreCase);
    }

    private void SubscribeToRealtime()
    {
        if (_realtimeSubscribed)
            return;

        Realtime.SignalReceived -=
            OnRealtimeSignalAsync;

        Realtime.SignalReceived +=
            OnRealtimeSignalAsync;

        _realtimeSubscribed = true;
    }

    private void UnsubscribeFromRealtime()
    {
        if (!_realtimeSubscribed)
            return;

        Realtime.SignalReceived -=
            OnRealtimeSignalAsync;

        _realtimeSubscribed = false;
    }

    private static Stage12TaskRow? RestoreSelection(
        IReadOnlyList<Stage12TaskRow> rows,
        Stage12TaskRow? previousSelection)
    {
        if (previousSelection is null ||
            rows.Count == 0)
        {
            return null;
        }

        return rows.FirstOrDefault(
            row =>
                row.TaskId ==
                    previousSelection.TaskId &&
                string.Equals(
                    row.ProjectCode,
                    previousSelection.ProjectCode,
                    StringComparison.OrdinalIgnoreCase));
    }

    private static string? ValidateProgressInput(
        Stage12TaskRow row,
        decimal newProgress,
        decimal work)
    {
        if (row.IsParent)
        {
            return
                "Parent tasks are calculated from their child tasks and cannot be updated directly.";
        }

        if (row.State !=
            TaskExecutionState.Executing)
        {
            return
                "Progress can only be recorded while the task is executing.";
        }

        if (newProgress < 0m ||
            newProgress > 100m)
        {
            return
                "Progress must be between 0 and 100.";
        }

        if (newProgress <= row.Progress)
        {
            return
                $"New progress must be greater than the current progress of {row.Progress:N2}%.";
        }

        if (work < 0m)
        {
            return
                "Work cannot be negative.";
        }

        return null;
    }

    private static string? NormalizeOptionalText(
        string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static string BuildFeedbackMessage(
        CommandFeedback feedback)
    {
        if (!string.IsNullOrWhiteSpace(
                feedback.Message))
        {
            return feedback.Message;
        }

        if (feedback.Issues is
            { Count: > 0 })
        {
            return string.Join(
                Environment.NewLine,
                feedback.Issues
                    .Where(issue =>
                        !string.IsNullOrWhiteSpace(
                            issue.Message))
                    .Select(issue =>
                        issue.Message));
        }

        if (!string.IsNullOrWhiteSpace(
                feedback.Code))
        {
            return
                $"The command was rejected with code '{feedback.Code}'.";
        }

        return
            "The command could not be completed.";
    }

    private static CommandFeedback CreateFailureFeedback(
        string code,
        string message)
    {
        return new CommandFeedback
        {
            Succeeded = false,
            Code = code,
            Message = message,
            Issues = Array.Empty<ExecutionValidationIssue>()
        };
    }

    private void SetWorkspaceError(
        string title,
        string message)
    {
        Error = new WorkspaceError(
            title,
            string.IsNullOrWhiteSpace(message)
                ? "An unexpected execution error occurred."
                : message.Trim());

        LoadState = WorkspaceLoadState.Error;
    }

    private void ThrowIfDisposed()
    {
        _disposeCts.Token
            .ThrowIfCancellationRequested();

        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }

    private async Task NotifyStateChangedAsync()
    {
        if (_disposed ||
            _disposeCts.IsCancellationRequested)
        {
            return;
        }

        try
        {
            await InvokeAsync(StateHasChanged);
        }
        catch (InvalidOperationException)
            when (_disposed)
        {
            // The renderer is already shutting down.
        }
        catch (OperationCanceledException)
            when (_disposeCts.IsCancellationRequested)
        {
            // The component is being disposed.
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        UnsubscribeFromRealtime();

        try
        {
            await _disposeCts.CancelAsync();
        }
        catch
        {
            // Cancellation must not stop component disposal.
        }

        try
        {
            await Realtime.DisposeAsync();
        }
        catch (OperationCanceledException)
        {
            // Expected during circuit shutdown.
        }
        catch (ObjectDisposedException)
        {
            // The coordinator was already disposed.
        }
        finally
        {
            _disposeCts.Dispose();
        }

        GC.SuppressFinalize(this);
    }
}