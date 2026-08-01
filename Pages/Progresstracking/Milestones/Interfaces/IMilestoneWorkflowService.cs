using SmartHouse.Pages.Progresstracking.Milestones.Dtos;

namespace SmartHouse.Pages.Progresstracking.Milestones.Interfaces
{
    public interface IMilestoneWorkflowService
    {
        Task<MilestoneOperationResult> SubmitTaskLinkRequestAsync(
    SubmitMilestoneTaskLinkWorkflowRequest request,
    CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> SubmitTaskRemovalRequestAsync(
            SubmitMilestoneTaskRemovalWorkflowRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> SubmitCompletionRequestAsync(
            SubmitMilestoneCompletionWorkflowRequest request,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> SubmitReopenRequestAsync(
            SubmitMilestoneReopenWorkflowRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<MilestoneWorkflowRequestRow>> GetPendingForCurrentApproverAsync(
            CancellationToken cancellationToken = default);

        Task<MilestoneWorkflowReviewModel?> GetReviewAsync(
            string requestNo,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> ApproveAsync(
            MilestoneWorkflowDecision decision,
            CancellationToken cancellationToken = default);

        Task<MilestoneOperationResult> RejectAsync(
            MilestoneWorkflowDecision decision,
            CancellationToken cancellationToken = default);
        Task<MilestoneApprovalAccessModel> GetCurrentApprovalAccessAsync(CancellationToken cancellationToken = default);
    }
}
