using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces
{
    public interface ITaskExecutionQueryService
    {
        Task<IReadOnlyList<TaskExecutionProjection>>GetCurrentProjectStatesAsync(CancellationToken cancellationToken = default);
        Task<TaskExecutionProjection?> GetCurrentProjectTaskStateAsync(int taskId,CancellationToken cancellationToken = default);
    }
}
