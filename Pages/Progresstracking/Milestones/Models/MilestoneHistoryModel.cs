namespace SmartHouse.Pages.Progresstracking.Milestones.Models
{
    public class MilestoneHistoryModel
    {
        public int AutoNumber { get; set; }

        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;

        public string ActionType { get; set; } = string.Empty;

        public string? OldStatus { get; set; }
        public string? NewStatus { get; set; }

        public string? FieldName { get; set; }
        public string? OldValue { get; set; }
        public string? NewValue { get; set; }

        public string? Remarks { get; set; }

        public string? PerformedByUserId { get; set; }
        public DateTime PerformedAtUtc { get; set; }

        public string Source { get; set; } = "MilestoneModule";
    }
}
