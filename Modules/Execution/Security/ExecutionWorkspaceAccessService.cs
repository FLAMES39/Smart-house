using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;

namespace SmartHouse.Modules.Execution.Security;

public interface IExecutionWorkspaceAccessService
{
    Task<ExecutionWorkspaceAccess> GetAsync(CancellationToken cancellationToken = default);
}

public sealed class ExecutionWorkspaceAccessService : IExecutionWorkspaceAccessService
{
    private readonly ICurrentUserService _users;
    private readonly IProjectContextService _projects;
    private readonly PermissionHelper _permissions;

    public ExecutionWorkspaceAccessService(
        ICurrentUserService users,
        IProjectContextService projects,
        PermissionHelper permissions)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _projects = projects ?? throw new ArgumentNullException(nameof(projects));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
    }

    public async Task<ExecutionWorkspaceAccess> GetAsync(CancellationToken cancellationToken = default)
    {
        var userTask = _users.GetCurrentUserAsync(cancellationToken);
        var projectTask = _projects.GetCurrentProjectAsync(cancellationToken);
        var viewTask = HasAsync(UserAccessRight.View, cancellationToken);
        var editTask = HasAsync(UserAccessRight.Edit, cancellationToken);
        var approveTask = HasAsync(UserAccessRight.Approve, cancellationToken);
        var createTask = HasAsync(UserAccessRight.Create, cancellationToken);
        var deleteTask = HasAsync(UserAccessRight.Delete, cancellationToken);

        await Task.WhenAll(userTask, projectTask, viewTask, editTask, approveTask, createTask, deleteTask);
        var user = await userTask;
        var project = await projectTask;

        return new ExecutionWorkspaceAccess
        {
            IsAuthenticated = user.IsAuthenticated && user.HasUser,
            HasProject = project.HasProject,
            IsAllProjects = project.IsAllProjects,
            ProjectCode = project.HasProject && !project.IsAllProjects ? project.ProjectId : null,
            CanView = await viewTask,
            CanEdit = await editTask,
            CanApprove = await approveTask,
            CanCreate = await createTask,
            CanDelete = await deleteTask
        };
    }

    private Task<bool> HasAsync(UserAccessRight right, CancellationToken token) =>
        _permissions.HasPermissionAsync(Stage12Constants.ExecutionControlRightCode, right, token);
}
