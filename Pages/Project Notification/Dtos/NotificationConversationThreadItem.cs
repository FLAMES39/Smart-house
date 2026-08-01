namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationConversationThreadItem
    {
        public string MessageId { get; set; } = string.Empty;
        public string ConversationId { get; set; } = string.Empty;
        public string? ParentMessageId { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;
        public string SenderResourceId { get; set; } = string.Empty;
        public string SenderResourceName { get; set; } = string.Empty;
        public DateTime? CreatedDate { get; set; }
        public bool HasAttachment { get; set; }
        public string? AttachmentName { get; set; }
        public string? AttachmentContentType { get; set; }
        public byte[]? AttachmentContent { get; set; }

    }
}
