namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceLifecycleNotificationService
    {
        Task NotifyTransferApproverAsync(
    string roleCode,
    string requestNo,
    int resourceId,
    string workflowCode,
    CancellationToken cancellationToken = default);

        Task NotifyOffboardingApproverAsync(
            string roleCode,
            string requestNo,
            int resourceId,
            string workflowCode,
            CancellationToken cancellationToken = default);

        Task NotifyTransferRequesterApprovedAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task NotifyTransferRequesterRejectedAsync(
            string requestNo,
            int resourceId,
            string reason,
            CancellationToken cancellationToken = default);

        Task NotifyOffboardingRequesterApprovedAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task NotifyOffboardingRequesterRejectedAsync(
            string requestNo,
            int resourceId,
            string reason,
            CancellationToken cancellationToken = default);
    }
}
