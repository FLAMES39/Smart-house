namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation
{
    public class AssignmentModel
    {

        public int ProjectCode { get; set; }
        public int Id { get; set; }
        public int TaskId { get; set; }
        public int ResourceId { get; set; }
        public double Unit { get; set; }

        public bool IsSelected { get; set; }

        public bool IsActive { get; set; } = true;
        public string AllocationStatus { get; set; } = "Active";
        public string? AllocationRequestNo { get; set; }

        public DateTime? DeactivatedAtUtc { get; set; }
        public string? DeactivatedByUserId { get; set; }
        public string? DeactivationReason { get; set; }

        public int? ReassignedFromResourceId { get; set; }
        public int? ReassignedToResourceId { get; set; }

        public DateTime? ClosedAtUtc { get; set; }
        public string? ClosedByUserId { get; set; }
        public string? ClosureReason { get; set; }

    }
}
