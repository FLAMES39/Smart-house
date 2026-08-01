namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class MilestoneTaskModel
    {
        public int AutoNumber { get; set; }

        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;

        public string TaskId { get; set; } = string.Empty;
        public string? ParentTaskId { get; set; }

        public string TaskName { get; set; } = string.Empty;
        public string? ParentTaskName { get; set; }

        public string Status { get; set; } = string.Empty;
        public string Priority { get; set; } = string.Empty;

        public decimal Progress { get; set; }
        public decimal BaselineDuration { get; set; }
        public decimal BaselineWorkHours { get; set; }
        public decimal BaselineCost { get; set; }
        public decimal AdditionalCost { get; set; }

        public DateTime? BaselineStartDate { get; set; }
        public DateTime? BaselineEndDate { get; set; }

        public string LinkType { get; set; } = "Required";
        public decimal Weight { get; set; } = 1.00m;
        public bool ContributesProgress { get; set; } = true;
        public bool IsActive { get; set; } = true;

        public int? ResourceId { get; set; }
        public string? ResourceName { get; set; }

        public string? LinkedByUserId { get; set; }
        public DateTime LinkedAtUtc { get; set; }

        public bool IsCompleted =>
            Status.Equals("Completed", StringComparison.OrdinalIgnoreCase) ||
            Progress >= 100;

        public bool IsDelayed =>
            BaselineEndDate.HasValue &&
            BaselineEndDate.Value.Date < DateTime.Today &&
            Progress < 100;
    }
}
