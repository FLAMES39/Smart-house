using SmartHouse.Modules.Execution.Ai.Models;

namespace SmartHouse.Modules.Execution.Ai.Interfaces
{
    public interface IExecutionEventCopilotService
    {
        Task<ExecutionEventCopilotResponse> AskAsync(
    ExecutionEventCopilotRequest request,
    CancellationToken cancellationToken = default);
    }
}
