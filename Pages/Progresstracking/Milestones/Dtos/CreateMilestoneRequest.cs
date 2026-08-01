namespace SmartHouse.Pages.Progresstracking.Milestones.Dtos
{
    public class CreateMilestoneRequest
    {
        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneName { get; set; } = string.Empty;
        public string? Description { get; set; }

        public DateTime? PlannedStartDate { get; set; }
        public DateTime? PlannedFinishDate { get; set; }
        public DateTime? BaselineFinishDate { get; set; }

        public string Priority { get; set; } = "Medium";
        public int? OwnerResourceId { get; set; }

        public string CompletionPolicy { get; set; } = "RequireLinkedTasksComplete";

        public string CreatedByUserId { get; set; } = string.Empty;
    }
}
