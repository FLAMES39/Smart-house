using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;

namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationCenterView
    {
        public List<NotificationResourceDashboardItem> Resources { get; set; } = new();
        public List<NotificationInboxItem> InboxItems { get; set; } = new();
        public ProjectNotificationDetailDto? SelectedNotification { get; set; }
        public int UnreadCount => InboxItems.Count(x => !x.IsRead);
        public int TotalCount => InboxItems.Count;
        public string? CurrentUserResourceId { get; set; }
        public bool IsCurrentUserResource { get; set; }
    }

}
