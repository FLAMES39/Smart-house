namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationCreateResult
    {
        public bool Succeeded { get; set; }
        public string NotificationId { get; set; } = string.Empty;
        public string Message { get; set; } = string.Empty;
        public static ProjectNotificationCreateResult Success(
            string notificationId,
            string message = "Notification created successfully.")
        {
            return new ProjectNotificationCreateResult
            {
                Succeeded = true,
                NotificationId = notificationId,
                Message = message
            };
        }
        public static ProjectNotificationCreateResult Failed(string message)
        {
            return new ProjectNotificationCreateResult
            {
                Succeeded = false,
                Message = message
            };
        }
    }
}
