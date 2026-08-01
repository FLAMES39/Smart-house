
namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionVerificationGovernance
{
    public string RequestNo { get; init; } = string.Empty;
    public Guid SubmissionCommandId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string CurrentRoleName { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public int ApprovalLevel { get; init; }
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public string LastDecisionByUserId { get; init; } = string.Empty;
    public string LastDecisionRoleCode { get; init; } = string.Empty;
    public string LastDecisionComment { get; init; } = string.Empty;
    public DateTime? LastDecisionAtUtc { get; init; }
    public string FinalDecisionByUserId { get; init; } = string.Empty;
    public string FinalDecisionComment { get; init; } = string.Empty;
    public DateTime? FinalDecisionAtUtc { get; init; }
    public IReadOnlyList<TaskCompletionVerificationWorkflowDecision>
        Decisions
    { get; init; } =
            Array.Empty<TaskCompletionVerificationWorkflowDecision>();
}

public sealed record TaskCompletionVerificationWorkflowDecision
{
    public long AutoNumber { get; init; }
    public string ActionCode { get; init; } = string.Empty;
    public string ActionedByUserId { get; init; } = string.Empty;
    public string RoleCode { get; init; } = string.Empty;
    public string RoleName { get; init; } = string.Empty;
    public int ApprovalLevel { get; init; }
    public string Comment { get; init; } = string.Empty;
    public DateTime ActionedAtUtc { get; init; }
}
