namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationReadRequest
    {
        public string NotificationId { get; set; } = string.Empty;
        public int ResourceId { get; set; }
    }
}
