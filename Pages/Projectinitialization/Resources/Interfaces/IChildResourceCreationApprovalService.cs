using SmartHouse.Pages.Projectinitialization.Resources.Dtos;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IChildResourceCreationApprovalService
    {
        Task<IReadOnlyList<ChildResourceCreationListItem>> GetPendingForCurrentApproverAsync(
    CancellationToken cancellationToken = default);

        Task<IReadOnlyList<ChildResourceCreationListItem>> GetRequestsForCurrentApproverAsync(
            CancellationToken cancellationToken = default);

        Task<ChildResourceCreationRequestRow> GetReviewAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task ApproveAsync(
            ChildResourceCreationDecision decision,
            CancellationToken cancellationToken = default);

        Task RejectAsync(
            ChildResourceCreationDecision decision,
            CancellationToken cancellationToken = default);
    }
}
