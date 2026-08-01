using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using SmartHouse.Pages.Shared.Models;

public sealed class Newtaskrepository
{
    private readonly ITaskManagementService _taskManagementService;

    public Newtaskrepository(ITaskManagementService taskManagementService)
    {
        _taskManagementService = taskManagementService ?? throw new ArgumentNullException(nameof(taskManagementService));
    }

    public async Task SaveTaskAsync(NewtaskModel addtask,CancellationToken cancellationToken = default)
    {
        await _taskManagementService.CreateTaskAsync(
            addtask,
            cancellationToken);
    }

    public async Task<IEnumerable<TaskIDModel>> FetchTaskListFromDatabaseAsync(CancellationToken cancellationToken = default)
    {
        return await _taskManagementService.GetParentTaskOptionsAsync(
            excludingTaskId: null,
            cancellationToken);
    }
}