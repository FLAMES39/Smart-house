namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class NotificationTokenDto
    {
        public int AutoNumber { get; set; }
        public string TokenCode { get; set; } = string.Empty;
        public string TokenName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
