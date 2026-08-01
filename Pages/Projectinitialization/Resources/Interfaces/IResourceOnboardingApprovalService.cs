using SmartHouse.Pages.Projectinitialization.Resources.Dtos;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceOnboardingApprovalService
    {
        Task<IReadOnlyList<ResourceOnboardingApprovalListItem>> GetPendingForCurrentApproverAsync(CancellationToken cancellationToken = default);
        Task<ResourceProfileView> GetReviewAsync(string requestNo,int resourceId,CancellationToken cancellationToken = default);
        Task ApproveAsync(ResourceOnboardingApprovalDecision decision,CancellationToken cancellationToken = default);
        Task RejectAsync(ResourceOnboardingApprovalDecision decision,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ResourceOnboardingApprovalListItem>> GetOnboardingsForCurrentApproverAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ResourceWorkflowTrailItem>> GetWorkflowTrailAsync(string requestNo,int resourceId,string workflowCode,CancellationToken cancellationToken = default);
    }
}
