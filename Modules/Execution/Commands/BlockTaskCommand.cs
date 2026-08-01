namespace SmartHouse.Modules.Execution.Commands;

public sealed record BlockTaskCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Severity { get; init; } = "Medium";
    public string Description { get; init; } = string.Empty;
    public string? OwnerUserId { get; init; }
    public DateTime? ExpectedResolutionAtUtc { get; init; }
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
