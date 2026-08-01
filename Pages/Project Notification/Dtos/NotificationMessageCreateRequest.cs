namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class NotificationMessageCreateRequest
    {
        public string? ConversationId { get; set; }
        public string? ParentMessageId { get; set; }
        public string CategoryCode { get; set; } = "MEMO";
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;
        public List<string> RecipientResourceIds { get; set; } = new();
        public List<string> DeliveryChannelCodes { get; set; } = new() { "SYSTEM" };
        public string? AttachmentName { get; set; }
        public string? AttachmentContentType { get; set; }
        public byte[]? AttachmentContent { get; set; }
        public bool SaveAsDraft { get; set; }
    }
}
