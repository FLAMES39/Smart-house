namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class MilestoneControlCenterModel
    {
        public MilestoneDashboardModel Dashboard { get; set; } = new();

        public List<ProjectMilestoneModel> Milestones { get; set; } = new();

        public List<MilestoneTaskModel> SelectedMilestoneTasks { get; set; } = new();

        public List<MilestoneHistoryModel> SelectedMilestoneHistory { get; set; } = new();

        public ProjectMilestoneModel? SelectedMilestone { get; set; }
    }
}
