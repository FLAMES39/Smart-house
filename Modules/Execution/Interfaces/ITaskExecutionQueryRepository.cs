using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces
{
    public interface ITaskExecutionQueryRepository
    {
        Task<IReadOnlyList<TaskExecutionProjection>> GetAsync(String? projectCode,CancellationToken cancellationToken = default);
        Task<TaskExecutionProjection?> GetTaskAsync(string projectCode,int taskId,CancellationToken cancellationToken = default);
    }
}
