namespace SmartHouse.Modules.Execution.Commands;

public sealed record CancelTaskCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Justification { get; init; } = string.Empty;
    public string ImpactStatement { get; init; } = string.Empty;
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
