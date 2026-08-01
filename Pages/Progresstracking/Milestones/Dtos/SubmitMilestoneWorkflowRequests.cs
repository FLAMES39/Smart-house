namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public sealed class SubmitMilestoneTaskLinkWorkflowRequest
    {
        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string? Remarks { get; set; }

        public List<LinkMilestoneTaskRequest> Tasks { get; set; } = new();
    }

    public sealed class SubmitMilestoneTaskRemovalWorkflowRequest
    {
        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string TaskId { get; set; } = string.Empty;

        public string RemovalReason { get; set; } = string.Empty;
    }

    public sealed class SubmitMilestoneCompletionWorkflowRequest
    {
        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string? CompletionRemarks { get; set; }

        public bool ForceCompleteWithJustification { get; set; }
    }

    public sealed class SubmitMilestoneReopenWorkflowRequest
    {
        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string ReopenReason { get; set; } = string.Empty;
    }
}
