namespace SmartHouse.Modules.Security.Authentication.Notifications.Hub
{
    public class NotificationCenterRealtimeEvent
    {
        public string ResourceId { get; set; } = string.Empty;
        public string EventType { get; set; } = string.Empty;
        public string ItemId { get; set; } = string.Empty;
        public DateTime RaisedAtUtc { get; set; } = DateTime.UtcNow;
    }
}
