using SmartHouse.Modules.Security.Authentication.Dtos;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface
{
    public interface ITopBarNotificationService
    {
        Task<IReadOnlyList<TopBarNotificationItem>> GetCurrentUserNotificationsAsync(CancellationToken cancellationToken = default);
    }
}
