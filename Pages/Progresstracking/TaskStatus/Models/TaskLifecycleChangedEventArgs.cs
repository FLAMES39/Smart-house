using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Models;

public sealed record TaskLifecycleChangedEventArgs
{
    public int TaskId { get; init; }
    public long ExecutionVersion { get; init; }
    public TaskExecutionState State { get; init; }
    public string Message { get; init; } = string.Empty;
}
