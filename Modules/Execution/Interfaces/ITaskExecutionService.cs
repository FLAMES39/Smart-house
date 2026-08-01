using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskExecutionService
{
    Task<ExecutionCommandResult> StartAsync(
        StartTaskCommand command,
        CancellationToken cancellationToken = default);
}
