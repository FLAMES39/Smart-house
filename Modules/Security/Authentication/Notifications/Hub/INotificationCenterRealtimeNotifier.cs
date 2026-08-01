namespace SmartHouse.Modules.Security.Authentication.Notifications.Hub
{
    public interface INotificationCenterRealtimeNotifier
    {
        Task NotifyResourceAsync(string resourceId, string eventType, string itemId, CancellationToken cancellationToken = default);
        Task NotifyResourcesAsync(IEnumerable<string> resourceIds, string eventType, string itemId, CancellationToken cancellationToken = default);
    }
}
