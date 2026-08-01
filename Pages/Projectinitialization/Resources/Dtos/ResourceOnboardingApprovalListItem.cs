namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceOnboardingApprovalListItem
    {
        public int ResourceId { get; set; }
        public string RequestNo { get; set; } = string.Empty;
        public string ResourceName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime? RequestDate { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public string CurrentRoleCode { get; set; } = string.Empty;
        public string SenderCode { get; set; } = string.Empty;
        public string DisplayName => string.IsNullOrWhiteSpace(ResourceName)
            ? $"Resource {ResourceId}"
            : ResourceName;
    }
}
