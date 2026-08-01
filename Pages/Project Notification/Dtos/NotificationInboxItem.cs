namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationInboxItem
    {
        public string NotificationId { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string BodyPreview { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string CreatedBy { get; set; } = string.Empty;
        public DateTime? CreatedDate { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public bool IsRead { get; set; }
        public bool HasAttachment { get; set; }
        public string ChannelSummary { get; set; } = string.Empty;
        public string DisplayDate =>
            CreatedDate.HasValue
                ? CreatedDate.Value.ToString("dd/MM/yyyy HH:mm")
                : string.Empty;
        public string ReadCssClass => IsRead
            ? "notification-card-read"
            : "notification-card-unread";
    }
}
