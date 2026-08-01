namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationResourceDashboardItem
    {
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNo { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string LastNotificationId { get; set; } = string.Empty;
        public string LastSubject { get; set; } = string.Empty;
        public string LastChannelSummary { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public byte[]? Picture { get; set; }
        public string PictureContentType { get; set; } = string.Empty;
        public bool HasPicture => Picture is { Length: > 0 };
        public string StatusCssClass =>
            Status.Equals("Active", StringComparison.OrdinalIgnoreCase)
                ? "resource-status-active"
                : Status.Equals("Pending", StringComparison.OrdinalIgnoreCase)
                    ? "resource-status-pending"
                    : Status.Equals("Rejected", StringComparison.OrdinalIgnoreCase)
                        ? "resource-status-rejected"
                        : "resource-status-neutral";
    }
}
