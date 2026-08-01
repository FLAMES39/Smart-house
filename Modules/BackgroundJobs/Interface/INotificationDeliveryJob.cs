namespace SmartHouse.Modules.BackgroundJobs.Interface
{
    public interface INotificationDeliveryJob
    {
        Task DispatchNotificationAsync(string notificationId, CancellationToken cancellationToken = default);
        Task DispatchResourceMessageAsync(string messageId, CancellationToken cancellationToken = default);
        Task CleanupExpiredNotificationsAsync(CancellationToken cancellationToken = default);
    }
}
