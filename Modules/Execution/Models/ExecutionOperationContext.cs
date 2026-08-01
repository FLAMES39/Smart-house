namespace SmartHouse.Modules.Execution.Governance.Models;

public sealed record ExecutionOperationContext
{
    public Guid CorrelationId { get; init; }
    public Guid? CausationId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int? TaskId { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string Source { get; init; } = string.Empty;
}
