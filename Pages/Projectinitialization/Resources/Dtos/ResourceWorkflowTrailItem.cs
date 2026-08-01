namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceWorkflowTrailItem
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string DisplayName { get; set; } = string.Empty;
        public string RoleCode { get; set; } = string.Empty;
        public string RoleName { get; set; } = string.Empty;
        public int Level { get; set; }
        public string Response { get; set; } = string.Empty;
        public DateTime? ActionTime { get; set; }
        public string Comment { get; set; } = string.Empty;
        public bool IsRequester { get; set; }
        public bool HasActioned { get; set; }
        public bool IsApproved =>
            string.Equals(Response, "Approved", StringComparison.OrdinalIgnoreCase);
        public bool IsRejected =>
            string.Equals(Response, "Rejected", StringComparison.OrdinalIgnoreCase);
    }
}
