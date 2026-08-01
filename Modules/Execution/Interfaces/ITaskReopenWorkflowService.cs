using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskReopenWorkflowService
{
    Task<TaskReopenRequestResult> SubmitAsync(
        SubmitTaskReopenRequestCommand command,
        CancellationToken cancellationToken = default);

    Task<TaskReopenRequestResult> DecideAsync(
        TaskReopenDecisionCommand command,
        CancellationToken cancellationToken = default);
}

public interface ITaskReopenQueryService
{
    Task<IReadOnlyList<TaskReopenRequestRow>> GetPendingForCurrentApproverAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenRequestRow>> GetActionedByCurrentUserAsync(
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenRequestRow>> GetMyRequestsAsync(
        CancellationToken cancellationToken = default);

    Task<TaskReopenApprovalDetails?> GetApprovalDetailsAsync(
        string requestNo,
        CancellationToken cancellationToken = default);

    Task<TaskReopenApprovalDetails?> GetActionedRequestDetailsAsync(
        string requestNo,
        CancellationToken cancellationToken = default);
}
