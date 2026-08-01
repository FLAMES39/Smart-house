namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class NotificationDeliveryChannelDto
    {
        public int AutoNumber { get; set; }
        public string ChannelCode { get; set; } = string.Empty;
        public string ChannelName { get; set; } = string.Empty;
        public string Description { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
