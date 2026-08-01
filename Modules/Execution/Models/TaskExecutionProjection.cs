namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskExecutionProjection
{
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public TaskExecutionState State { get; init; }
    public TaskExecutionPhase Phase { get; init; }
    public long Version { get; init; }
    public Guid? LastCommandId { get; init; }
    public string LastCommandCode { get; init; } = string.Empty;
    public string? BlockReasonCode { get; init; }
    public string? BlockReason { get; init; }
    public string? VerificationStatus { get; init; }
    public string? LastChangedByUserId { get; init; }
    public DateTime LastChangedAtUtc { get; init; }
}
