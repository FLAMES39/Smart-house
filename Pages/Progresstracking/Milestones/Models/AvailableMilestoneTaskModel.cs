namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class AvailableMilestoneTaskModel
    {
        public string ProjectId { get; set; } = string.Empty;
        public string TaskId { get; set; } = string.Empty;
        public string? ParentTaskId { get; set; }
        public string TaskName { get; set; } = string.Empty;
        public string? ParentTaskName { get; set; }
        public string Status { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;
        public decimal Progress { get; set; }
        public decimal Work { get; set; }
        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }
        public int? ResourceId { get; set; }
        public string? ResourceName { get; set; }
    }
}
