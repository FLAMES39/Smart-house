using Microsoft.AspNetCore.Components;
using Syncfusion.Blazor.Grids;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Application.Services;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Security;
using SmartHouse.Modules.Execution.Application.Models;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class TaskReopenBase : ComponentBase
{
    [Inject] protected ITaskReopenQueryService Queries { get; set; } = default!;
    [Inject] protected ITaskReopenWorkflowService Workflow { get; set; } = default!;
    [Inject] protected IExecutionWorkspaceAccessService AccessService { get; set; } = default!;
    protected WorkspaceLoadState LoadState { get; set; }
    protected WorkspaceError? Error { get; set; }
    protected IReadOnlyList<TaskReopenRequestRow> Pending { get; set; } = Array.Empty<TaskReopenRequestRow>();
    protected IReadOnlyList<TaskReopenRequestRow> Mine { get; set; } = Array.Empty<TaskReopenRequestRow>();
    protected IReadOnlyList<TaskReopenRequestRow> Actioned { get; set; } = Array.Empty<TaskReopenRequestRow>();
    protected TaskReopenRequestRow? Selected { get; set; }
    protected ExecutionWorkspaceAccess Access { get; set; } = new();
    protected IReadOnlyList<ExecutionValidationIssue> Issues { get; set; } = Array.Empty<ExecutionValidationIssue>();
    protected bool Busy { get; set; }
    protected bool CanDecide => Access.CanApprove && Selected is not null && !Busy;

    protected override Task OnInitializedAsync() => ReloadAsync();
    protected async Task ReloadAsync()
    {
        LoadState = WorkspaceLoadState.Loading;
        try
        {
            Access = await AccessService.GetAsync();
            if (!Access.CanReadWorkspace) { LoadState = WorkspaceLoadState.Unauthorized; return; }
            var pending = Queries.GetPendingForCurrentApproverAsync();
            var mine = Queries.GetMyRequestsAsync();
            var actioned = Queries.GetActionedByCurrentUserAsync();
            await Task.WhenAll(pending, mine, actioned);
            Pending = await pending; Mine = await mine; Actioned = await actioned;
            LoadState = Pending.Count + Mine.Count + Actioned.Count == 0 ? WorkspaceLoadState.Empty : WorkspaceLoadState.Ready;
        }
        catch (Exception ex) { Error = new("Task reopen workspace failed", ex.Message); LoadState = WorkspaceLoadState.Error; }
    }
    protected void OnRowSelected(RowSelectEventArgs<TaskReopenRequestRow> args) => Selected = args.Data;
    protected Task ApproveAsync() => DecideAsync(true);
    protected Task RejectAsync() => DecideAsync(false);
    private async Task DecideAsync(bool approve)
    {
        if (Selected is null || Busy) return;
        Busy = true;
        try
        {
            var id = Guid.NewGuid();
            //var result = await Workflow.DecideAsync(new TaskReopenDecisionCommand(id, id, Selected.RequestNo, approve, approve ? "Reopen request approved." : "Reopen request rejected after review.", Stage12Constants.SourceReopen));
            var command = new TaskReopenDecisionCommand
            {
                DecisionId = id,
                CorrelationId = id,
                RequestNo = Selected.RequestNo,
                Approve = approve,
                Comment = approve
                    ? "Reopen request approved."
                    : "Reopen request rejected after review.",
                            Source = Stage12Constants.SourceReopen
                        };

            var result =
                await Workflow.DecideAsync(command);
            Issues = CommandFeedbackFactory.From(result).Issues;
            await ReloadAsync();
        }
        finally { Busy = false; }
    }
}
