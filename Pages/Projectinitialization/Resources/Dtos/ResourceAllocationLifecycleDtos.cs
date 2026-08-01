namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceAllocationLifecycleDtos
    {
        public sealed class AllocationLifecycleResult
        {
            public bool Succeeded { get; init; }
            public string Message { get; init; } = string.Empty;
            public string? RequestNo { get; init; }
            public string? WorkflowCode { get; init; }

            public static AllocationLifecycleResult Success(
                string requestNo,
                string workflowCode,
                string message)
            {
                return new AllocationLifecycleResult
                {
                    Succeeded = true,
                    RequestNo = requestNo,
                    WorkflowCode = workflowCode,
                    Message = message
                };
            }

            public static AllocationLifecycleResult Failed(string message)
            {
                return new AllocationLifecycleResult
                {
                    Succeeded = false,
                    Message = message
                };
            }
        }

        public sealed class AllocationLifecycleSubmitRequest
        {
            public int ProjectCode { get; set; }
            public int TaskId { get; set; }
            public int ResourceId { get; set; }

            public string RequestType { get; set; } = "Deactivate";

            public int? NewResourceId { get; set; }
            public decimal? NewUnit { get; set; }

            public string ContinuityMode { get; set; } = "Normal";

            public string Reason { get; set; } = string.Empty;
            public string? Remarks { get; set; }
        }

        public sealed class AllocationLifecycleDecision
        {
            public string RequestNo { get; set; } = string.Empty;
            public int ResourceId { get; set; }
            public string Comment { get; set; } = string.Empty;
        }

        public sealed class AllocationRequestRow
        {
            public string RequestNo { get; set; } = string.Empty;
            public string RequestType { get; set; } = string.Empty;

            public string ProjectCode { get; set; } = string.Empty;
            public string TaskId { get; set; } = string.Empty;
            public string TaskName { get; set; } = string.Empty;

            public int ResourceId { get; set; }
            public string ResourceName { get; set; } = string.Empty;
            public decimal CurrentUnit { get; set; }

            public int? NewResourceId { get; set; }
            public string NewResourceName { get; set; } = string.Empty;
            public decimal? NewUnit { get; set; }

            public string OldAllocationStatus { get; set; } = string.Empty;
            public string TaskStatusAtRequest { get; set; } = string.Empty;
            public decimal TaskProgressAtRequest { get; set; }
            public decimal TaskWorkAtRequest { get; set; }

            public string ContinuityMode { get; set; } = string.Empty;
            public bool RequiresHandover { get; set; }

            public string WorkflowCode { get; set; } = string.Empty;
            public string CurrentRoleCode { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;

            public string Reason { get; set; } = string.Empty;
            public string Remarks { get; set; } = string.Empty;

            public string RequestedByUserId { get; set; } = string.Empty;
            public string RequestedByName { get; set; } = string.Empty;
            public DateTime? RequestedAtUtc { get; set; }

            public bool IsPending =>
                string.Equals(Status, "Pending", StringComparison.OrdinalIgnoreCase);

            public bool IsReassignment =>
                string.Equals(RequestType, "Reassign", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(RequestType, "Handover", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(RequestType, "TransferContinuity", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(RequestType, "OffboardingContinuity", StringComparison.OrdinalIgnoreCase);
        }

        public sealed class AllocationSnapshot
        {
            public int AssignmentId { get; set; }
            public int ProjectCode { get; set; }
            public int TaskId { get; set; }
            public string TaskName { get; set; } = string.Empty;

            public int ResourceId { get; set; }
            public string ResourceName { get; set; } = string.Empty;
            public decimal Unit { get; set; }

            public bool IsActive { get; set; }
            public string AllocationStatus { get; set; } = string.Empty;
            public string? AllocationRequestNo { get; set; }

            public string TaskStatus { get; set; } = string.Empty;
            public decimal TaskProgress { get; set; }
            public decimal TaskWork { get; set; }

            public DateTime? TaskStartDate { get; set; }
            public DateTime? TaskEndDate { get; set; }
            public decimal TaskDuration { get; set; }

            public bool HasStarted =>
                TaskProgress > 0 ||
                TaskWork > 0 ||
                string.Equals(TaskStatus, "In Progress", StringComparison.OrdinalIgnoreCase) ||
                string.Equals(TaskStatus, "Completed", StringComparison.OrdinalIgnoreCase);
        }

        public sealed class AllocationResourceOption
        {
            public int ResourceId { get; set; }
            public string ResourceName { get; set; } = string.Empty;
            public string ProjectCode { get; set; } = string.Empty;
            public string ResourceStatus { get; set; } = string.Empty;
            public string ResourceAvailability { get; set; } = string.Empty;

            public string DisplayText =>
                $"{ResourceName} ({ResourceId})";
        }

        public sealed class AllocationHistoryRow
        {
            public int HistoryId { get; set; }

            public string RequestNo { get; set; } = string.Empty;
            public string ActionType { get; set; } = string.Empty;

            public string ProjectCode { get; set; } = string.Empty;
            public string TaskId { get; set; } = string.Empty;
            public string TaskName { get; set; } = string.Empty;

            public int? OldResourceId { get; set; }
            public string OldResourceName { get; set; } = string.Empty;
            public decimal? OldUnit { get; set; }
            public string OldAllocationStatus { get; set; } = string.Empty;

            public int? NewResourceId { get; set; }
            public string NewResourceName { get; set; } = string.Empty;
            public decimal? NewUnit { get; set; }
            public string NewAllocationStatus { get; set; } = string.Empty;

            public string TaskStatusAtClosure { get; set; } = string.Empty;
            public decimal TaskProgressAtClosure { get; set; }
            public decimal TaskWorkAtClosure { get; set; }

            public string ContinuityMode { get; set; } = string.Empty;

            public string Reason { get; set; } = string.Empty;
            public string Remarks { get; set; } = string.Empty;

            public string ActionByUserId { get; set; } = string.Empty;
            public string ActionByName { get; set; } = string.Empty;
            public DateTime? ActionAtUtc { get; set; }
        }
    }
}
