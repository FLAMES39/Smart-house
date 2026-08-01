namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class LinkMilestoneTaskRequest
    {
        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;

        public string TaskId { get; set; } = string.Empty;
        public string? ParentTaskId { get; set; }

        public string LinkType { get; set; } = "Required";
        public decimal Weight { get; set; } = 1.00m;
        public bool ContributesProgress { get; set; } = true;

        public string LinkedByUserId { get; set; } = string.Empty;
    }
}
