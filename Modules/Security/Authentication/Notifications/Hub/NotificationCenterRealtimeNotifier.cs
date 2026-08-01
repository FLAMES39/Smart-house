using Microsoft.AspNetCore.SignalR;
using SmartHouse.Modules.Security.Authentication.Notifications.Hubs;
namespace SmartHouse.Modules.Security.Authentication.Notifications.Hub
;

public sealed class NotificationCenterRealtimeNotifier : INotificationCenterRealtimeNotifier
{
    private readonly IHubContext<NotificationCenterHub> _hubContext;
    private readonly ILogger<NotificationCenterRealtimeNotifier> _logger;

    public NotificationCenterRealtimeNotifier(
        IHubContext<NotificationCenterHub> hubContext,
        ILogger<NotificationCenterRealtimeNotifier> logger)
    {
        _hubContext = hubContext;
        _logger = logger;
    }

    public async Task NotifyResourceAsync(
        string resourceId,
        string eventType,
        string itemId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return;

        var groupName = NotificationCenterHub.BuildResourceGroupName(resourceId);

        var payload = new NotificationCenterRealtimeEvent
        {
            ResourceId = resourceId.Trim(),
            EventType = eventType.Trim(),
            ItemId = itemId.Trim(),
            RaisedAtUtc = DateTime.UtcNow
        };

        await _hubContext.Clients
            .Group(groupName)
            .SendAsync(
                "ReceiveNotificationCenterUpdate",
                payload,
                cancellationToken);

        _logger.LogInformation(
            "Realtime notification sent. ResourceId: {ResourceId}, EventType: {EventType}, ItemId: {ItemId}",
            resourceId,
            eventType,
            itemId);
    }

    public async Task NotifyResourcesAsync(
        IEnumerable<string> resourceIds,
        string eventType,
        string itemId,
        CancellationToken cancellationToken = default)
    {
        var distinctResourceIds = resourceIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        foreach (var resourceId in distinctResourceIds)
        {
            await NotifyResourceAsync(
                resourceId,
                eventType,
                itemId,
                cancellationToken);
        }
    }
}