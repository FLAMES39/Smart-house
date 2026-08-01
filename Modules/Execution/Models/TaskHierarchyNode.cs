namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskHierarchyNode
{
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int? ParentTaskId { get; init; }

    public decimal Progress { get; init; }
    public decimal Work { get; init; }
    public decimal Duration { get; init; }

    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }

    public string Status { get; init; } = string.Empty;

    public TaskExecutionState ExecutionState { get; init; }
        = TaskExecutionState.Prepared;

    public TaskExecutionPhase ExecutionPhase { get; init; }
        = TaskExecutionPhase.Readiness;

    public long ExecutionVersion { get; init; }
}
