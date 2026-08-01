namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ChildResourceCreationListItem
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string ResourceType { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public DateTime? RequestDate { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public string CurrentRoleCode { get; set; } = string.Empty;
    }
}
