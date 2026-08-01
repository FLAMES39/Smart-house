namespace SmartHouse.Modules.Execution.Commands;

public sealed record SubmitTaskReopenRequestCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; } = Guid.NewGuid();
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public decimal TargetProgress { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Reason { get; init; } = string.Empty;
    public string ImpactStatement { get; init; } = string.Empty;
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
