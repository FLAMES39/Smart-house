namespace SmartHouse.Pages.Progresstracking.Milestones.Interfaces
{
    public interface IMilestoneWorkflowNotificationService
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
            string? remarks,
            CancellationToken cancellationToken = default);
    }
}
