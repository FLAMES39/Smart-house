namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public sealed class MilestoneWorkflowRequestRow
    {
        public int AutoNumber { get; set; }

        public string RequestNo { get; set; } = string.Empty;

        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string MilestoneName { get; set; } = string.Empty;

        public string RequestType { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public string PreparedBy { get; set; } = string.Empty;

        public DateTime RequestDate { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;

        public string CurrentRoleCode { get; set; } = string.Empty;

        public int? ResourceId { get; set; }

        public string? Remarks { get; set; }
        public int TaskCount { get; set; }
    }

    public sealed class MilestoneWorkflowTaskRequestRow
    {
        public int AutoNumber { get; set; }

        public string RequestNo { get; set; } = string.Empty;

        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string TaskId { get; set; } = string.Empty;

        public string? ParentTaskId { get; set; }

        public string? TaskName { get; set; }

        public string RequestAction { get; set; } = string.Empty;

        public string? LinkType { get; set; }

        public decimal Weight { get; set; }

        public bool ContributesProgress { get; set; }

        public string? Reason { get; set; }
    }

    public sealed class MilestoneWorkflowReviewModel
    {
        public MilestoneWorkflowRequestRow Header { get; set; } = new();

        public List<MilestoneWorkflowTaskRequestRow> Tasks { get; set; } = new();
    }
}
