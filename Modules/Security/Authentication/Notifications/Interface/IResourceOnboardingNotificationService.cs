namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface
{
    public interface IResourceOnboardingNotificationService
    {
        Task NotifyApproverAsync(string roleCode,string requestNo,int resourceId,string workflowCode,CancellationToken cancellationToken = default);
        Task NotifyRequesterApprovedAsync(string requestNo,int resourceId,CancellationToken cancellationToken = default);
        Task NotifyRequesterRejectedAsync(string requestNo,int resourceId,string? remarks,CancellationToken cancellationToken = default);
    }
}
