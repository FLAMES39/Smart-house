namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class UpdateMilestoneRequest
    {
        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;

        public string MilestoneName { get; set; } = string.Empty;
        public string? Description { get; set; }

        public DateTime? PlannedStartDate { get; set; }
        public DateTime? PlannedFinishDate { get; set; }
        public DateTime? BaselineFinishDate { get; set; }

        public string Priority { get; set; } = "Medium";
        public string Status { get; set; } = "Not Started";

        public int? OwnerResourceId { get; set; }
        public string CompletionPolicy { get; set; } = "RequireLinkedTasksComplete";

        public string ModifiedByUserId { get; set; } = string.Empty;
    }
}
