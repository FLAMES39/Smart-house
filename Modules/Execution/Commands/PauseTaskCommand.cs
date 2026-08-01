namespace SmartHouse.Modules.Execution.Commands;

public sealed record PauseTaskCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public DateTime? ExpectedResumeAtUtc { get; init; }
    public string Source { get; init; } = "TaskExecutionCommandCenter";
}
