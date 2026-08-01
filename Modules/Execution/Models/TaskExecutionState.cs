namespace SmartHouse.Modules.Execution.Models;

public enum TaskExecutionState
{
    Draft = 0,
    Planned = 10,
    Prepared = 20,
    Executing = 30,
    Paused = 40,
    Blocked = 50,
    Verifying = 60,
    Completed = 70,
    Cancelled = 80
}
