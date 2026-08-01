namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public sealed class ResourceTransferSubmitRequest
    {
        public int ResourceId { get; set; }
        public int? NewParentResourceId { get; set; }
        public string? NewProjectCode { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Remarks { get; set; }
    }

    public sealed class ResourceOffboardingSubmitRequest
    {
        public int ResourceId { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public bool DeactivateLogin { get; set; } = true;
    }

    public sealed class ResourceLifecycleDecision
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string Comment { get; set; } = string.Empty;
    }

    public sealed class ResourceLifecycleSubmissionResult
    {
        public bool Succeeded { get; init; }
        public string Message { get; init; } = string.Empty;
        public string RequestNo { get; init; } = string.Empty;
        public string WorkflowCode { get; init; } = string.Empty;

        public static ResourceLifecycleSubmissionResult Success(
            string requestNo,
            string workflowCode,
            string message)
        {
            return new ResourceLifecycleSubmissionResult
            {
                Succeeded = true,
                RequestNo = requestNo,
                WorkflowCode = workflowCode,
                Message = message
            };
        }

        public static ResourceLifecycleSubmissionResult Failed(string message)
        {
            return new ResourceLifecycleSubmissionResult
            {
                Succeeded = false,
                Message = message
            };
        }
    }

    public sealed class ResourceTransferRequestRow
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;

        public int? OldParentResourceId { get; set; }
        public string OldParentName { get; set; } = string.Empty;

        public int? NewParentResourceId { get; set; }
        public string NewParentName { get; set; } = string.Empty;

        public string OldProjectCode { get; set; } = string.Empty;
        public string NewProjectCode { get; set; } = string.Empty;

        public string RequestedByUserId { get; set; } = string.Empty;
        public DateTime? RequestedAtUtc { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;
        public string CurrentRoleCode { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public string Reason { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
    }

    public sealed class ResourceOffboardingRequestRow
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string ResourceName { get; set; } = string.Empty;

        public string OldResourceStatus { get; set; } = string.Empty;
        public string OldProgressStatus { get; set; } = string.Empty;
        public string OldResourceAvailability { get; set; } = string.Empty;
        public bool OldUserActive { get; set; }

        public string RequestedByUserId { get; set; } = string.Empty;
        public DateTime? RequestedAtUtc { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;
        public string CurrentRoleCode { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public string Reason { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
        public bool DeactivateLogin { get; set; }
    }

    public sealed class ResourceLifecycleHistoryRow
    {
        public string ReferenceNo { get; set; } = string.Empty;
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string ActionByUserId { get; set; } = string.Empty;
        public DateTime? ActionAtUtc { get; set; }
        public string Reason { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
    }
}
