namespace SmartHouse.Modules.Execution.Models;

public sealed record ParentRollupResult
{
    public int TaskId { get; init; }
    public int? ParentTaskId { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal CurrentProgress { get; init; }
    public decimal Work { get; init; }
    public decimal Duration { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }
    public TaskExecutionState PreviousState { get; init; }
    public TaskExecutionState CurrentState { get; init; }
    public long PreviousVersion { get; init; }
    public long CurrentVersion { get; init; }
}
