namespace SmartHouse.Modules.Execution.Commands;

public sealed record TaskReopenDecisionCommand
{
    public Guid DecisionId { get; init; } = Guid.NewGuid();
    public Guid CorrelationId { get; init; }
    public string RequestNo { get; init; } = string.Empty;
    public bool Approve { get; init; }
    public string Comment { get; init; } = string.Empty;
    public string Source { get; init; } = "TaskReopenApproval";
}
