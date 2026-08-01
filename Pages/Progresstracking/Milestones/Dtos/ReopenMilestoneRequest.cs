namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class ReopenMilestoneRequest
    {
        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;
        public string ReopenedByUserId { get; set; } = string.Empty;
        public string ReopenReason { get; set; } = string.Empty;
    }
}
