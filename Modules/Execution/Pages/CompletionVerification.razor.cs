using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Application.Services;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Security;
using Syncfusion.Blazor.Grids;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class CompletionVerificationBase
    : ComponentBase
{
    [Inject]
    protected ITaskCompletionVerificationQueryService Queries
    {
        get;
        set;
    } = default!;

    [Inject]
    protected ITaskCompletionVerificationCommandService Commands
    {
        get;
        set;
    } = default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService
    {
        get;
        set;
    } = default!;

    protected WorkspaceLoadState LoadState { get; set; }

    protected WorkspaceError? Error { get; set; }

    protected IReadOnlyList<TaskCompletionVerificationQueueItem>
        Items
    { get; set; } =
        Array.Empty<TaskCompletionVerificationQueueItem>();

    protected TaskCompletionVerificationQueueItem? Selected
    {
        get;
        set;
    }

    protected IReadOnlyList<ExecutionValidationIssue> Issues
    {
        get;
        set;
    } = Array.Empty<ExecutionValidationIssue>();

    protected ExecutionWorkspaceAccess Access { get; set; } = new();

    protected bool Busy { get; set; }

    protected bool CanApprove =>
        Access.CanApproveProject &&
        Selected is not null &&
        !Busy;

    protected override Task OnInitializedAsync()
    {
        return ReloadAsync();
    }

    protected async Task ReloadAsync()
    {
        LoadState = WorkspaceLoadState.Loading;
        Error = null;

        try
        {
            Access = await AccessService.GetAsync();

            if (!Access.CanReadWorkspace)
            {
                Items =
                    Array.Empty<
                        TaskCompletionVerificationQueueItem>();

                Selected = null;
                LoadState = WorkspaceLoadState.Unauthorized;
                return;
            }

            var selectedSubmissionCommandId =
                Selected?.SubmissionCommandId;

            var result =
                await Queries.GetPendingAsync();

            Items =
                result.Items ??
                Array.Empty<
                    TaskCompletionVerificationQueueItem>();

            Selected =
                selectedSubmissionCommandId.HasValue
                    ? Items.FirstOrDefault(item =>
                        item.SubmissionCommandId ==
                        selectedSubmissionCommandId.Value)
                    : null;

            LoadState =
                Items.Count == 0
                    ? WorkspaceLoadState.Empty
                    : WorkspaceLoadState.Ready;
        }
        catch (Exception ex)
        {
            Items =
                Array.Empty<
                    TaskCompletionVerificationQueueItem>();

            Selected = null;

            Error = new WorkspaceError(
                "Verification workspace failed",
                ex.Message);

            LoadState = WorkspaceLoadState.Error;
        }
    }

    protected void OnRowSelected(
        RowSelectEventArgs<
            TaskCompletionVerificationQueueItem> args)
    {
        Selected = args.Data;
    }

    protected Task ApproveSelectedAsync()
    {
        return DecideAsync(approve: true);
    }

    protected Task ReturnSelectedAsync()
    {
        return DecideAsync(approve: false);
    }

    private async Task DecideAsync(bool approve)
    {
        if (Selected is null || Busy)
            return;

        var selectedItem = Selected;

        Busy = true;
        Error = null;

        try
        {
            var commandId = Guid.NewGuid();

            CommandFeedback feedback;

            if (approve)
            {
                var command =
                    new VerifyTaskCompletionCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = selectedItem.TaskId,
                        ExpectedVersion =
                            selectedItem.ExecutionVersion,
                        VerificationComment =
                            "Completion evidence reviewed " +
                            "and approved.",
                        Source =
                            Stage12Constants.SourceVerification
                    };

                var result =
                    await Commands.ApproveAsync(command);

                feedback =
                    CommandFeedbackFactory.From(result);
            }
            else
            {
                var command =
                    new ReturnTaskForReworkCommand
                    {
                        CommandId = commandId,
                        CorrelationId = commandId,
                        TaskId = selectedItem.TaskId,
                        ExpectedVersion =
                            selectedItem.ExecutionVersion,
                        ReasonCode =
                            "QualityReassessment",
                        DecisionComment =
                            "Completion evidence requires " +
                            "correction.",
                        Source =
                            Stage12Constants.SourceVerification
                    };

                var result =
                    await Commands.ReturnForReworkAsync(command);

                feedback =
                    CommandFeedbackFactory.From(result);
            }

            Issues =
                feedback.Issues ??
                Array.Empty<ExecutionValidationIssue>();

            await ReloadAsync();
        }
        catch (Exception ex)
        {
            Error = new WorkspaceError(
                approve
                    ? "Completion approval failed"
                    : "Return for rework failed",
                ex.Message);
        }
        finally
        {
            Busy = false;

            await InvokeAsync(StateHasChanged);
        }
    }
}