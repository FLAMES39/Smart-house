using SmartHouse.Pages.Projectinitialization.Tasks.Dtos;
using SmartHouse.Pages.Shared.Models;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Interfaces
{
    public interface ITaskManagementService
    {
        Task<TaskAccessRights> GetCurrentUserRightsAsync(CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TaskModel>> GetTasksAsync(string? status = null,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<TaskIDModel>> GetParentTaskOptionsAsync(string? excludingTaskId = null,CancellationToken cancellationToken = default);
        Task<string> GetNextTaskIdAsync(CancellationToken cancellationToken = default);
        Task<string> CreateTaskAsync(NewtaskModel model,CancellationToken cancellationToken = default);
        Task UpdateTaskAsync(TaskModel model,CancellationToken cancellationToken = default);
        Task DeleteTaskAsync(string taskId,CancellationToken cancellationToken = default);
    }
}
