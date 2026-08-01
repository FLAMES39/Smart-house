namespace SmartHouse.Modules.Execution.Commands;

public sealed record ReturnTaskForReworkCommand
{
    public Guid CommandId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public int TaskId { get; init; }
    public long ExpectedVersion { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string DecisionComment { get; init; } = string.Empty;
    public string Source { get; init; } = "TaskCompletionVerification";
}
