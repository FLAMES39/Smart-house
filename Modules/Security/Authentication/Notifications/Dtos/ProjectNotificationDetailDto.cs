namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationDetailDto
    {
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
        public string? ConversationId { get; set; }
        public string? ParentMessageId { get; set; }
        public string? SenderResourceId { get; set; }
        public string? MessageType { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;

        public string? AttachmentName { get; set; }
        public string? AttachmentContentType { get; set; }
        public byte[]? AttachmentContent { get; set; }

        public DateTime? ExpiryDate { get; set; }
        public DateTime? CreatedDate { get; set; }

        public string CreatedBy { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public bool IsRead { get; set; }
        public DateTime? ReadDate { get; set; }
        public DateTime? LastViewedDate { get; set; }
    }

}
