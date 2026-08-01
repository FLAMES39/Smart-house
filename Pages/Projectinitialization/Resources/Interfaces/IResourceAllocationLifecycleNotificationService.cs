namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceAllocationLifecycleNotificationService
    {
        Task NotifyApproverAsync(
    string roleCode,
    string requestNo,
    int resourceId,
    string workflowCode,
    CancellationToken cancellationToken = default);

        Task NotifyRequesterApprovedAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task NotifyRequesterRejectedAsync(
            string requestNo,
            int resourceId,
            string reason,
            CancellationToken cancellationToken = default);

        Task NotifyOldResourceClosedAsync(
            string requestNo,
            int resourceId,
            CancellationToken cancellationToken = default);

        Task NotifyNewResourceAssignedAsync(
            string requestNo,
            int newResourceId,
            CancellationToken cancellationToken = default);
    }
}
