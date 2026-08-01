namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskReopenApprovalSnapshot
{
    public string RequestNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string TaskName { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string CurrentRoleName { get; init; } = string.Empty;
    public long SubmittedVersion { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal TargetProgress { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string ImpactStatement { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public string RequestedByName { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public int ApprovalLevel { get; init; }
    public long RowVersion { get; init; }

    public string ExecutionState { get; init; } = string.Empty;
    public string ExecutionPhase { get; init; } = string.Empty;
    public long ExecutionVersion { get; init; }
    public string LegacyTaskStatus { get; init; } = string.Empty;
    public DateTime? TaskStartDate { get; init; }
    public DateTime? TaskEndDate { get; init; }
    public decimal DurationDays { get; init; }
    public decimal TaskWork { get; init; }
    public int ReopenRequestCount { get; init; }
}

public sealed record TaskReopenRoleDirectoryItem
{
    public string RoleCode { get; init; } = string.Empty;
    public string RoleName { get; init; } = string.Empty;
}

public sealed record TaskReopenWorkflowTrailItem
{
    public long AutoNumber { get; init; }
    public string RequestNo { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string ActionCode { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public DateTime? ActionAtUtc { get; init; }
    public int Level { get; init; }

    // This mapping follows the current TaskReopenWorkflowService write contract:
    // workflowtrail.rolename stores the workflow role code and
    // workflowtrail.rolecode stores the actor user ID.
    public string WorkflowRoleCode { get; init; } = string.Empty;
    public string WorkflowRoleName { get; init; } = string.Empty;
    public string ActionedByUserId { get; init; } = string.Empty;
    public string ActionedByName { get; init; } = string.Empty;
}

public sealed record TaskReopenApproverMemberItem
{
    public string UserId { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string RoleCode { get; init; } = string.Empty;
    public string RoleName { get; init; } = string.Empty;
}

public sealed record TaskReopenAssignedResourceItem
{
    public int ResourceId { get; init; }
    public string ResourceName { get; init; } = string.Empty;
    public string ResourceRole { get; init; } = string.Empty;
    public decimal Unit { get; init; }
    public string AllocationStatus { get; init; } = string.Empty;
}

public sealed record TaskReopenExecutionAuditItem
{
    public long AutoNumber { get; init; }
    public string EventId { get; init; } = string.Empty;
    public string CommandId { get; init; } = string.Empty;
    public string CommandCode { get; init; } = string.Empty;
    public string PreviousState { get; init; } = string.Empty;
    public string NewState { get; init; } = string.Empty;
    public decimal? PreviousProgress { get; init; }
    public decimal? NewProgress { get; init; }
    public long? PreviousVersion { get; init; }
    public long NewVersion { get; init; }
    public string PerformedByUserId { get; init; } = string.Empty;
    public DateTime PerformedAtUtc { get; init; }
    public string Comment { get; init; } = string.Empty;
}

public sealed record TaskReopenWorkflowStepItem
{
    public int Level { get; init; }
    public string RoleCode { get; init; } = string.Empty;
    public string RoleName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string CssClass { get; init; } = string.Empty;
    public string DecisionAction { get; init; } = string.Empty;
    public string DecisionComment { get; init; } = string.Empty;
    public string DecidedByUserId { get; init; } = string.Empty;
    public string DecidedByName { get; init; } = string.Empty;
    public DateTime? DecidedAtUtc { get; init; }
    public bool IsCurrent { get; init; }
    public bool IsFinal { get; init; }
}

public sealed record TaskReopenDecisionTimelineItem
{
    public long Sequence { get; init; }
    public int Level { get; init; }
    public string ActionCode { get; init; } = string.Empty;
    public string ActionText { get; init; } = string.Empty;
    public string CssClass { get; init; } = string.Empty;
    public string RoleCode { get; init; } = string.Empty;
    public string RoleName { get; init; } = string.Empty;
    public string ActionedByUserId { get; init; } = string.Empty;
    public string ActionedByName { get; init; } = string.Empty;
    public DateTime? ActionAtUtc { get; init; }
    public string Comment { get; init; } = string.Empty;
}

public sealed record TaskReopenApprovalDetails
{
    public TaskReopenRequestRow Request { get; init; } = new();
    public string WorkflowName { get; init; } = string.Empty;
    public int CurrentLevel { get; init; }
    public int TotalLevels { get; init; }
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string CurrentRoleName { get; init; } = string.Empty;
    public string? NextRoleCode { get; init; }
    public string? NextRoleName { get; init; }
    public bool IsFinalLevel { get; init; }
    public bool CanCurrentUserAction { get; init; }

    public string RequestedByName { get; init; } = string.Empty;
    public string ExecutionState { get; init; } = string.Empty;
    public string ExecutionPhase { get; init; } = string.Empty;
    public long ExecutionVersion { get; init; }
    public DateTime? TaskStartDate { get; init; }
    public DateTime? TaskEndDate { get; init; }
    public decimal DurationDays { get; init; }
    public decimal TaskWork { get; init; }
    public decimal ProgressReduction { get; init; }
    public decimal? EstimatedScheduleImpactDays { get; init; }
    public int ReopenRequestCount { get; init; }
    public int VerificationEventCount { get; init; }
    public DateTime? LastCompletionAtUtc { get; init; }

    public IReadOnlyList<TaskReopenWorkflowStepItem> WorkflowSteps { get; init; }
        = Array.Empty<TaskReopenWorkflowStepItem>();

    public IReadOnlyList<TaskReopenDecisionTimelineItem> DecisionTimeline { get; init; }
        = Array.Empty<TaskReopenDecisionTimelineItem>();

    public IReadOnlyList<TaskReopenApproverMemberItem> CurrentRoleMembers { get; init; }
        = Array.Empty<TaskReopenApproverMemberItem>();

    public IReadOnlyList<TaskReopenApproverMemberItem> NextRoleMembers { get; init; }
        = Array.Empty<TaskReopenApproverMemberItem>();

    public IReadOnlyList<TaskReopenAssignedResourceItem> AssignedResources { get; init; }
        = Array.Empty<TaskReopenAssignedResourceItem>();

    public IReadOnlyList<TaskReopenExecutionAuditItem> ExecutionAudit { get; init; }
        = Array.Empty<TaskReopenExecutionAuditItem>();
}
