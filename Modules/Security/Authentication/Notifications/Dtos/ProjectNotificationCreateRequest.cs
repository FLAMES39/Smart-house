namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationCreateRequest
    {
        public string CategoryCode { get; set; } = string.Empty;
        public string TargetScopeCode { get; set; } = string.Empty;
        public string? ProjectId { get; set; }
        public string? TaskId { get; set; }
        public int? ResourceId { get; set; }
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;
        public string? AttachmentName { get; set; }
        public string? AttachmentContentType { get; set; }
        public byte[]? AttachmentContent { get; set; }
        public DateTime? ExpiryDate { get; set; }
        public List<string> DeliveryChannelCodes { get; set; } = new();
        public string? CreatedBy { get; set; }

    }
}
