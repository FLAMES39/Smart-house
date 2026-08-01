using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskCompletionVerificationQueryService
    : ITaskCompletionVerificationQueryService
{
    private readonly ITaskCompletionVerificationQueryRepository _repository;
    private readonly IProjectContextService _projectContextService;

    public TaskCompletionVerificationQueryService(
        ITaskCompletionVerificationQueryRepository repository,
        IProjectContextService projectContextService)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
    }

    public async Task<TaskCompletionVerificationQueueResult> GetPendingAsync(
        CancellationToken cancellationToken = default)
    {
        var context = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!context.HasProject)
            return new TaskCompletionVerificationQueueResult();

        var projectCode = context.IsAllProjects
            ? null
            : context.ProjectId;

        var items = await _repository.GetPendingAsync(
            projectCode,
            cancellationToken);

        return new TaskCompletionVerificationQueueResult
        {
            Items = items,
            IsAllProjects = context.IsAllProjects,
            ActiveProjectCode = context.IsAllProjects
                ? null
                : context.ProjectId
        };
    }

    public async Task<TaskCompletionVerificationQueueResult> GetRoleHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        var context = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!context.HasProject)
            return new TaskCompletionVerificationQueueResult();

        var projectCode = context.IsAllProjects
            ? null
            : context.ProjectId;

        var items = await _repository.GetRoleHistoryAsync(
            projectCode,
            cancellationToken);

        return new TaskCompletionVerificationQueueResult
        {
            Items = items,
            IsAllProjects = context.IsAllProjects,
            ActiveProjectCode = context.IsAllProjects
                ? null
                : context.ProjectId
        };
    }

    public async Task<TaskCompletionVerificationDetails?> GetDetailsAsync(
        Guid submissionCommandId,
        CancellationToken cancellationToken = default)
    {
        if (submissionCommandId == Guid.Empty)
            return null;

        var context = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!context.HasProject)
            return null;

        return await _repository.GetDetailsAsync(
            submissionCommandId,
            context.IsAllProjects ? null : context.ProjectId,
            cancellationToken);
    }

    public async Task<TaskCompletionVerificationDetails?>
        GetRoleHistoryDetailsAsync(
            Guid submissionCommandId,
            CancellationToken cancellationToken = default)
    {
        if (submissionCommandId == Guid.Empty)
            return null;

        var context = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!context.HasProject)
            return null;

        return await _repository.GetRoleHistoryDetailsAsync(
            submissionCommandId,
            context.IsAllProjects ? null : context.ProjectId,
            cancellationToken);
    }

    public async Task<TaskCompletionVerificationGovernance?>
        GetGovernanceAsync(
            Guid submissionCommandId,
            CancellationToken cancellationToken = default)
    {
        if (submissionCommandId == Guid.Empty)
            return null;

        var context = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!context.HasProject)
            return null;

        return await _repository.GetGovernanceAsync(
            submissionCommandId,
            context.IsAllProjects ? null : context.ProjectId,
            cancellationToken);
    }
}
