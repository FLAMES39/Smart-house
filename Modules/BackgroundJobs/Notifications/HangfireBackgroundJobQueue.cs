using Hangfire;
using Hangfire.States;
using SmartHouse.Modules.BackgroundJobs.Interface;

namespace SmartHouse.Modules.BackgroundJobs.Notifications;

public sealed class HangfireBackgroundJobQueue : IBackgroundJobQueue
{
    private readonly IBackgroundJobClient _backgroundJobClient;

    public HangfireBackgroundJobQueue(IBackgroundJobClient backgroundJobClient)
    {
        _backgroundJobClient = backgroundJobClient ?? throw new ArgumentNullException(nameof(backgroundJobClient));
    }

    public string EnqueueNotificationDelivery(string notificationId)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
            throw new ArgumentException("Notification id is required.", nameof(notificationId));

        return _backgroundJobClient.Create<INotificationDeliveryJob>(
            job => job.DispatchNotificationAsync(notificationId.Trim(), CancellationToken.None),
            new EnqueuedState("notifications"));
    }

    public string EnqueueResourceMessageDelivery(string messageId)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            throw new ArgumentException("Message id is required.", nameof(messageId));

        return _backgroundJobClient.Create<INotificationDeliveryJob>(
            job => job.DispatchResourceMessageAsync(messageId.Trim(), CancellationToken.None),
            new EnqueuedState("emails"));
    }
}