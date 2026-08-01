namespace SmartHouse.Modules.Execution.Commands;

public sealed record RestoreCancelledTaskCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public decimal TargetProgress { get; init; }
    public string Justification { get; init; } = string.Empty;
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
