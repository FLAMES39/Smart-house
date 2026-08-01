namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class CompleteMilestoneRequest
    {
        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;

        public string CompletedByUserId { get; set; } = string.Empty;

        public string? CompletionRemarks { get; set; }

        public bool ForceCompleteWithJustification { get; set; }
    }
}
