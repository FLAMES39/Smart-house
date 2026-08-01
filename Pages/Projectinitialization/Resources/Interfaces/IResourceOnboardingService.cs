using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceOnboardingService
    {
        Task<ResourceOnboardingProfile?> GetCurrentUserProfileAsync();

        Task<ResourceOnboardingReview?> GetPendingOnboardingAsync(int resourceId);

        Task<string> GenerateRequestNumberAsync();

        Task SaveDraftAsync(ResourceOnboardingRequest request);

        Task<WorkflowSubmissionResult> SubmitOnboardingAsync(ResourceOnboardingRequest request);

        Task<bool> HasPendingApprovalAsync(int resourceId);

        Task<bool> IsOnboardingCompletedAsync(int resourceId);
        Task<bool> UserCanApproveAsync(string requestNo);
        Task ApproveAsync(string requestNo, string remarks);
        Task RejectAsync(string requestNo, string remarks);
        Task PromoteApprovedDataAsync(string requestNo);
        Task<ResourceProfileView?> GetCurrentResourceProfileAsync();
    }
}
