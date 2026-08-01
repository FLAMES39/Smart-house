namespace SmartHouse.Modules.Execution.Models;

public enum TaskExecutionPhase
{
    Planning = 0,
    Readiness = 10,
    Delivery = 20,
    Verification = 30,
    Closure = 40
}
