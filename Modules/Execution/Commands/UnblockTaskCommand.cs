namespace SmartHouse.Modules.Execution.Commands;

public sealed record UnblockTaskCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public string ResolutionComment { get; init; } = string.Empty;
    public string? EvidenceReference { get; init; }
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
