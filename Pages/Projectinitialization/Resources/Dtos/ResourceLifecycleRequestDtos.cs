namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public enum ResourceLifecycleRequestType
    {
        Transfer = 1,
        Offboarding = 2
    }

    public sealed class ResourceLifecycleRequestListItem
    {
        public ResourceLifecycleRequestType RequestType { get; set; }

        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;

        public string OldParentName { get; set; } = string.Empty;
        public string NewParentName { get; set; } = string.Empty;

        public string OldProjectCode { get; set; } = string.Empty;
        public string NewProjectCode { get; set; } = string.Empty;

        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;

        public DateTime? RequestedAtUtc { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string CurrentRoleCode { get; set; } = string.Empty;

        public string Reason { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;

        public bool DeactivateLogin { get; set; }

        public bool CanApproveCurrentUser { get; set; }
        public bool CanRejectCurrentUser { get; set; }

        public string RequestTypeText => RequestType == ResourceLifecycleRequestType.Transfer
            ? "Transfer"
            : "Offboarding";

        public bool IsPending => string.Equals(Status, "Pending", StringComparison.OrdinalIgnoreCase);
    }

    public sealed class ResourceLifecycleHistoryListItem
    {
        public ResourceLifecycleRequestType RequestType { get; set; }

        public string ReferenceNo { get; set; } = string.Empty;
        public string RequestNo { get; set; } = string.Empty;

        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;

        public string OldParentName { get; set; } = string.Empty;
        public string NewParentName { get; set; } = string.Empty;

        public string OldProjectCode { get; set; } = string.Empty;
        public string NewProjectCode { get; set; } = string.Empty;

        public string ActionByUserId { get; set; } = string.Empty;
        public string ActionByName { get; set; } = string.Empty;

        public DateTime? ActionAtUtc { get; set; }

        public string Reason { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;

        public string RequestTypeText => RequestType == ResourceLifecycleRequestType.Transfer
            ? "Transfer"
            : "Offboarding";
    }

    public sealed class ResourceLifecycleCounts
    {
        public int TransferRequests { get; set; }
        public int OffboardingRequests { get; set; }
        public int PendingTransferApprovals { get; set; }
        public int PendingOffboardingApprovals { get; set; }
        public int TransferHistory { get; set; }
        public int OffboardingHistory { get; set; }

        public int TotalPending => PendingTransferApprovals + PendingOffboardingApprovals;
    }
}
