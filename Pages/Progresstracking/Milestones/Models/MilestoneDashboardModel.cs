namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class MilestoneDashboardModel
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;

        public int TotalMilestones { get; set; }
        public int NotStartedMilestones { get; set; }
        public int InProgressMilestones { get; set; }
        public int CompletedMilestones { get; set; }
        public int AtRiskMilestones { get; set; }
        public int DelayedMilestones { get; set; }

        public int TotalLinkedTasks { get; set; }
        public int CompletedLinkedTasks { get; set; }
        public int DelayedLinkedTasks { get; set; }

        public decimal OverallMilestoneProgress { get; set; }
        public int AverageRiskScore { get; set; }
        public int AverageHealthScore { get; set; }
    }
}

