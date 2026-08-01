using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Interfaces;

public interface IModelGovernanceWorkflowRepository
{
    Task<ModelApprovalCommandResult> SubmitAsync(
        ModelApprovalSubmissionCommand command,
        ModelGovernanceWorkflowPreview workflow,
        string actorUserId,
        string actorAppCode,
        CancellationToken cancellationToken = default);

    Task<ModelApprovalRuntime?> GetPendingRuntimeAsync(
        string databaseCode,
        Guid modelVersionId,
        CancellationToken cancellationToken = default);

    Task<ModelApprovalCommandResult> DecideAsync(
        ModelApprovalDecisionCommand command,
        string actorUserId,
        string actorAppCode,
        string actorRoleCode,
        int actorRoleLevel,
        string? nextRoleCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModelApprovalQueueItem>> GetPendingForRoleAsync(
        string databaseCode,
        string roleCode,
        CancellationToken cancellationToken = default);
}

public interface IModelGovernanceWorkflowService
{
    Task<ModelGovernanceWorkflowPreview> GetWorkflowPreviewAsync(
        CancellationToken cancellationToken = default);

    Task<ModelApprovalCommandResult> SubmitAsync(
        ModelApprovalSubmissionCommand command,
        CancellationToken cancellationToken = default);

    Task<ModelApprovalCommandResult> ApproveAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default);

    Task<ModelApprovalCommandResult> RejectAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default);

    Task<ModelApprovalCommandResult> ReturnAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ModelApprovalQueueItem>> GetCurrentApproverQueueAsync(
        CancellationToken cancellationToken = default);
}
