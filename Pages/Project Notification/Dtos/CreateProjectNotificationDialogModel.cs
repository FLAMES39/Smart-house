namespace SmartHouse.Pages.Project_Notification.Dtos
{
    public class CreateProjectNotificationDialogModel
    {
        public string CategoryCode { get; set; } = string.Empty;
        public string TargetScopeCode { get; set; } = string.Empty;

        public string? ProjectId { get; set; }
        public string? TaskId { get; set; }
        public string? ResourceId { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;  
        public string BodyPlainText { get; set; } = string.Empty;   
        public DateTime? ExpiryDate { get; set; }
        public List<string> DeliveryChannelCodes { get; set; } = new();
        public string? AttachmentName { get; set; }
        public string? AttachmentContentType { get; set; }
        public byte[]? AttachmentContent { get; set; }
        public bool HasAttachment => AttachmentContent is { Length: > 0 };
    }
}
