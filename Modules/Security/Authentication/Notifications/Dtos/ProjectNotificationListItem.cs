namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationListItem
    {
        public int AutoNumber { get; set; }
        public string NotificationId { get; set; } = string.Empty;
        public string CategoryCode { get; set; } = string.Empty;
        public string CategoryName { get; set; } = string.Empty;
        public string TargetScopeCode { get; set; } = string.Empty;
        public string TargetScopeName { get; set; } = string.Empty;
        public string? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public string? TaskId { get; set; }
        public string? TaskName { get; set; }
        public int? ResourceId { get; set; }
        public string? ResourceName { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;
        public bool HasAttachment { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public DateTime? CreatedDate { get; set; }
        public string CreatedBy { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
}
