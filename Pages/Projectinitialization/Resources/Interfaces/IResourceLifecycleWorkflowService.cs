using SmartHouse.Pages.Projectinitialization.Resources.Dtos;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceLifecycleWorkflowService
    {
        Task<ResourceLifecycleSubmissionResult> SubmitTransferAsync(
    ResourceTransferSubmitRequest request,
    CancellationToken cancellationToken = default);

        Task<ResourceLifecycleSubmissionResult> SubmitOffboardingAsync(
            ResourceOffboardingSubmitRequest request,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceTransferRequestRow>> GetPendingTransferRequestsForCurrentApproverAsync(
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceOffboardingRequestRow>> GetPendingOffboardingRequestsForCurrentApproverAsync(
            CancellationToken cancellationToken = default);

        Task<ResourceTransferRequestRow?> GetTransferReviewAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task<ResourceOffboardingRequestRow?> GetOffboardingReviewAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task ApproveTransferAsync(
            ResourceLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task RejectTransferAsync(
            ResourceLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task ApproveOffboardingAsync(
            ResourceLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task RejectOffboardingAsync(
            ResourceLifecycleDecision decision,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleHistoryRow>> GetTransferHistoryAsync(
            int resourceId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleHistoryRow>> GetOffboardingHistoryAsync(
            int resourceId,
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetTransferParentOptionsAsync(int resourceId,CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleProjectOption>> GetTransferProjectOptionsAsync(
            int resourceId,
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetOffboardingResourceOptionsAsync(
            CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetTransferResourceOptionsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<ResourceLifecycleRequestListItem>> GetTransferRequestsAsync(
    CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleRequestListItem>> GetOffboardingRequestsAsync(
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleHistoryListItem>> GetAllTransferHistoryAsync(
            CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ResourceLifecycleHistoryListItem>> GetAllOffboardingHistoryAsync(
            CancellationToken cancellationToken = default);

        Task<ResourceLifecycleCounts> GetLifecycleCountsAsync(
            CancellationToken cancellationToken = default);
    }
}
