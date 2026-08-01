using Hangfire;
using SmartHouse.Modules.BackgroundJobs.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;

namespace SmartHouse.Modules.BackgroundJobs.Notifications;

public sealed class NotificationDeliveryJob : INotificationDeliveryJob
{
    private readonly IProjectNotificationService _notificationService;
    private readonly ILogger<NotificationDeliveryJob> _logger;

    public NotificationDeliveryJob(
        IProjectNotificationService notificationService,
        ILogger<NotificationDeliveryJob> logger)
    {
        _notificationService = notificationService;
        _logger = logger;
    }

    [Queue("notifications")]
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 60, 180, 300, 600, 900 })]
    public async Task DispatchNotificationAsync(
        string notificationId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
            return;

        _logger.LogInformation(
            "Starting notification delivery job. NotificationId: {NotificationId}",
            notificationId);

        await _notificationService.DispatchNotificationChannelsAsync(
            notificationId,
            cancellationToken);

        _logger.LogInformation(
            "Completed notification delivery job. NotificationId: {NotificationId}",
            notificationId);
    }

    [Queue("emails")]
    [AutomaticRetry(Attempts = 5, DelaysInSeconds = new[] { 60, 180, 300, 600, 900 })]
    public async Task DispatchResourceMessageAsync(
        string messageId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return;

        await _notificationService.DispatchResourceMessageChannelsAsync(
            messageId,
            cancellationToken);
    }

    [Queue("default")]
    [AutomaticRetry(Attempts = 3)]
    public async Task CleanupExpiredNotificationsAsync(
        CancellationToken cancellationToken = default)
    {
        await _notificationService.CleanupExpiredNotificationsAsync(cancellationToken);
    }
}