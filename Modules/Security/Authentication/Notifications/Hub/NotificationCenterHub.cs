

using Microsoft.AspNetCore.SignalR;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Hubs;

public sealed class NotificationCenterHub : Microsoft.AspNetCore.SignalR.Hub
{
    public async Task JoinResourceGroup(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return;

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            BuildResourceGroupName(resourceId));
    }

    public async Task LeaveResourceGroup(string resourceId)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return;

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            BuildResourceGroupName(resourceId));
    }

    public static string BuildResourceGroupName(string resourceId)
    {
        return $"notification-resource-{resourceId.Trim()}";
    }
}