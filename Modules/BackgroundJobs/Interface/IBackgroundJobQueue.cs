namespace SmartHouse.Modules.BackgroundJobs.Interface
{
    public interface IBackgroundJobQueue
    {
        string EnqueueNotificationDelivery(string notificationId);
        string EnqueueResourceMessageDelivery(string messageId);
    }
}
