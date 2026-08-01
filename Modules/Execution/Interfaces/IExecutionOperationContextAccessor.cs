using SmartHouse.Modules.Execution.Governance.Models;

namespace SmartHouse.Modules.Execution.Governance.Interfaces;

public interface IExecutionOperationContextAccessor
{
    ExecutionOperationContext? Current { get; }
    IDisposable Push(ExecutionOperationContext context);
}
