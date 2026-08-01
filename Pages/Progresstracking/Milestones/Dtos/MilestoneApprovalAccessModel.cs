namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class MilestoneApprovalAccessModel
    {
        public bool CanApprove { get; set; }
        public string CurrentRoleCode { get; set; } = string.Empty;
        public int PendingCount { get; set; }
        public List<MilestoneWorkflowRequestRow> PendingRequests { get; set; } = new();
        public string? Message { get; set; }
    }
}
