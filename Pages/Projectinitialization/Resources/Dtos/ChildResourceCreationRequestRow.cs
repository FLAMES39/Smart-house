namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ChildResourceCreationRequestRow
    {
        public string RequestNo { get; set; } = string.Empty;

        public int RequestedResourceId { get; set; }
        public string RequestedResourceName { get; set; } = string.Empty;
        public string RequestedResourceDescription { get; set; } = string.Empty;
        public string RequestedResourceType { get; set; } = string.Empty;
        public decimal RequestedResourceCost { get; set; }
        public string RequestedResourceLocation { get; set; } = string.Empty;
        public string RequestedResourceAvailability { get; set; } = string.Empty;
        public string RequestedResourceStatus { get; set; } = string.Empty;

        public string ContactName { get; set; } = string.Empty;
        public string ContactEmail { get; set; } = string.Empty;
        public string PhoneNo { get; set; } = string.Empty;
        public string ContactId { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Company { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public decimal MaxUnits { get; set; }

        public string ProjectCode { get; set; } = string.Empty;

        public string RequestedByUserId { get; set; } = string.Empty;
        public int RequestedByUserPk { get; set; }
        public int ParentResourceId { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public string RequestRemarks { get; set; } = string.Empty;
        public string ApprovalRemarks { get; set; } = string.Empty;

        public DateTime? CreatedAtUtc { get; set; }
        public string ApprovedByUserId { get; set; } = string.Empty;
        public DateTime? ApprovedAtUtc { get; set; }
        public string RejectedByUserId { get; set; } = string.Empty;
        public DateTime? RejectedAtUtc { get; set; }
    }
}
