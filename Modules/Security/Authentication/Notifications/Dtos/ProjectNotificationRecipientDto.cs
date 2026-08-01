namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos
{
    public class ProjectNotificationRecipientDto
    {
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string PhoneNo { get; set; } = string.Empty;
        public string? ProjectId { get; set; }
        public string? ProjectName { get; set; }
        public string? TaskId { get; set; }
        public string? TaskName { get; set; }
    }
}
