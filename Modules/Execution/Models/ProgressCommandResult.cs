namespace SmartHouse.Modules.Execution.Models;

public sealed record ProgressCommandResult
{
    public Guid CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public bool Succeeded { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;

    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }

    public TaskExecutionState? PreviousState { get; init; }
    public TaskExecutionState? CurrentState { get; init; }
    public TaskExecutionPhase? PreviousPhase { get; init; }
    public TaskExecutionPhase? CurrentPhase { get; init; }

    public long? PreviousVersion { get; init; }
    public long? CurrentVersion { get; init; }

    public decimal? PreviousProgress { get; init; }
    public decimal? CurrentProgress { get; init; }
    public decimal? ProjectProgress { get; init; }

    public IReadOnlyList<ParentRollupResult> ParentRollups { get; init; }
        = Array.Empty<ParentRollupResult>();

    public IReadOnlyList<ExecutionValidationIssue> Issues { get; init; }
        = Array.Empty<ExecutionValidationIssue>();
}
