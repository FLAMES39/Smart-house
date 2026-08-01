namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class ProjectMilestoneModel
    {
        public int AutoNumber { get; set; }

        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;
        public string MilestoneName { get; set; } = string.Empty;
        public string? Description { get; set; }

        public DateTime? PlannedStartDate { get; set; }
        public DateTime? PlannedFinishDate { get; set; }
        public DateTime? BaselineFinishDate { get; set; }
        public DateTime? ActualStartDate { get; set; }
        public DateTime? ActualFinishDate { get; set; }

        public string Status { get; set; } = "Not Started";
        public string Priority { get; set; } = "Medium";

        public decimal Progress { get; set; }
        public int HealthScore { get; set; }
        public int RiskScore { get; set; }

        public int? OwnerResourceId { get; set; }
        public string? OwnerUserId { get; set; }
        public string? OwnerResourceName { get; set; }

        public string CompletionPolicy { get; set; } = "RequireLinkedTasksComplete";
        public string? CompletionRemarks { get; set; }

        public bool IsActive { get; set; } = true;
        public bool IsLocked { get; set; }

        public string? CreatedByUserId { get; set; }
        public DateTime CreatedAtUtc { get; set; }

        public string? ModifiedByUserId { get; set; }
        public DateTime? ModifiedAtUtc { get; set; }

        public string? CompletedByUserId { get; set; }
        public DateTime? CompletedAtUtc { get; set; }

        public string? ReopenedByUserId { get; set; }
        public DateTime? ReopenedAtUtc { get; set; }

        public int LinkedTaskCount { get; set; }
        public int CompletedTaskCount { get; set; }
        public int DelayedTaskCount { get; set; }
        public int BlockedTaskCount { get; set; }

        public bool IsCompleted =>
            Status.Equals("Completed", StringComparison.OrdinalIgnoreCase);

        public bool IsDelayed =>
            Status.Equals("Delayed", StringComparison.OrdinalIgnoreCase);

        public bool IsAtRisk =>
            Status.Equals("At Risk", StringComparison.OrdinalIgnoreCase) || RiskScore >= 70;
    }
}
