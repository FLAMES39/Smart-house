using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskExecutionQueryService
    : ITaskExecutionQueryService
{
    private const string TaskRightCode = "taskmanagement";

    private readonly ITaskExecutionQueryRepository _repository;
    private readonly IProjectContextService _projectContextService;
    private readonly PermissionHelper _permissionHelper;

    public TaskExecutionQueryService(
        ITaskExecutionQueryRepository repository,
        IProjectContextService projectContextService,
        PermissionHelper permissionHelper)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));

        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(
                nameof(projectContextService));

        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(
                nameof(permissionHelper));
    }

    public async Task<IReadOnlyList<TaskExecutionProjection>>
        GetCurrentProjectStatesAsync(
            CancellationToken cancellationToken = default)
    {
        var canView = await CanViewAsync(cancellationToken);

        if (!canView)
            return Array.Empty<TaskExecutionProjection>();

        var context =
            await _projectContextService.GetCurrentProjectAsync(
                cancellationToken);

        if (!context.HasProject)
            return Array.Empty<TaskExecutionProjection>();

        return await _repository.GetAsync(
            context.IsAllProjects
                ? null
                : context.ProjectId,
            cancellationToken);
    }

    public async Task<TaskExecutionProjection?>
        GetCurrentProjectTaskStateAsync(
            int taskId,
            CancellationToken cancellationToken = default)
    {
        if (taskId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(taskId),
                "Task ID must be greater than zero.");
        }

        var canView = await CanViewAsync(cancellationToken);

        if (!canView)
            return null;

        var context =
            await _projectContextService.GetCurrentProjectAsync(
                cancellationToken);

        if (!context.HasProject ||
            context.IsAllProjects)
        {
            return null;
        }

        return await _repository.GetTaskAsync(
            context.ProjectId,
            taskId,
            cancellationToken);
    }

    private Task<bool> CanViewAsync(
        CancellationToken cancellationToken)
    {
        return _permissionHelper.HasPermissionAsync(
            TaskRightCode,
            UserAccessRight.View,
            cancellationToken);
    }
}