namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionWorkflowRoute
{
    public bool Succeeded { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string FirstRoleCode { get; init; } = string.Empty;
    public string RequesterContactId { get; init; } = string.Empty;
}

public sealed record TaskCompletionWorkflowRuntime
{
    public string RequestNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public Guid SubmissionCommandId { get; init; }
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public long SubmittedVersion { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal SubmittedProgress { get; init; }
    public decimal SubmittedWork { get; init; }
    public string SubmissionComment { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public int ApprovalLevel { get; init; }
    public long RowVersion { get; init; }
    public string ResourceContactId { get; init; } = string.Empty;
    public string PendingRoleCode { get; init; } = string.Empty;
    public string PendingWorkflowCode { get; init; } = string.Empty;
    public string PendingSenderCode { get; init; } = string.Empty;
}
