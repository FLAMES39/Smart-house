namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskExecutionRecord
{
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public TaskExecutionState State { get; init; }
    public TaskExecutionPhase Phase { get; init; }
    public long Version { get; init; }
    public string LastCommandCode { get; init; } = string.Empty;
    public DateTime LastChangedAtUtc { get; init; }
    public TaskExecutionState? PreviousOperationalState { get; init; }
    public string? StateReasonCode { get; init; }
    public string? StateReason { get; init; }
    public string? StateOwnerUserId { get; init; }
    public DateTime? StateEffectiveAtUtc { get; init; }
    public DateTime? ExpectedResolutionAtUtc { get; init; }
    public DateTime? PausedAtUtc { get; init; }
    public DateTime? BlockedAtUtc { get; init; }
    public DateTime? CancelledAtUtc { get; init; }
    public DateTime? ReopenedAtUtc { get; init; }
    public string? LifecycleMetadataJson { get; init; }
}
