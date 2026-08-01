namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskReopenRequestResult
{
    public bool Succeeded { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string RequestNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string Status { get; init; } = string.Empty;
    public string? CurrentRoleCode { get; init; }
    public bool TaskWasReopened { get; init; }
    public long? CurrentExecutionVersion { get; init; }
    public IReadOnlyList<ExecutionValidationIssue> Issues { get; init; }
        = Array.Empty<ExecutionValidationIssue>();
}

public sealed record TaskReopenWorkflowRuntime
{
    public string ResourceContactId { get; init; } = string.Empty;
    public string RequestNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public long SubmittedVersion { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal TargetProgress { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string ImpactStatement { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public int ApprovalLevel { get; init; }
    public long RowVersion { get; init; }
    public int? ResourceId { get; init; }
    public string PendingRoleCode { get; init; } = string.Empty;
    public string PendingWorkflowCode { get; init; } = string.Empty;
    public string PendingSenderCode { get; init; } = string.Empty;
    public string PreviousStatus { get; init; } = "Completed";
    public DateTime? CompletionDateUtc { get; init; }
    public decimal DurationConsumedDays { get; init; }
    public string DeliverableName { get; init; } = string.Empty;
    public string PreviousVerificationStatus { get; init; } = "Verified";
}

public sealed record TaskReopenRequestRow
{
    public string RequestNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string TaskName { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public long SubmittedVersion { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal TargetProgress { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string ImpactStatement { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public int ApprovalLevel { get; init; }
    public string CurrentRoleName { get; init; } = string.Empty;
    public int CurrentLevel { get; init; }
    public int TotalLevels { get; init; }
    public string? NextRoleCode { get; init; }
    public string? NextRoleName { get; init; }
    public string PreviousStatus { get; init; } = "Completed";
    public DateTime? CompletionDateUtc { get; init; }
    public decimal DurationConsumedDays { get; init; }
    public string DeliverableName { get; init; } = string.Empty;
    public string PreviousVerificationStatus { get; init; } = "Verified";

}
