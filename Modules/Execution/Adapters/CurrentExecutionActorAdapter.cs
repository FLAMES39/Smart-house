using SmartHouse.Modules.Execution.Intelligence.Services;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Security.Authorization.Interfaces;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class CurrentExecutionActorAdapter : ICurrentExecutionActor
{
    private readonly ICurrentUserService _users;
    private readonly IProjectContextService _projects;
    private readonly ISecurityScopeService _scope;
    private readonly IExecutionIntegrationRepository _integration;

    public CurrentExecutionActorAdapter(
        ICurrentUserService users,
        IProjectContextService projects,
        ISecurityScopeService scope,
        IExecutionIntegrationRepository integration)
    {
        _users = users ?? throw new ArgumentNullException(nameof(users));
        _projects = projects ?? throw new ArgumentNullException(nameof(projects));
        _scope = scope ?? throw new ArgumentNullException(nameof(scope));
        _integration = integration ?? throw new ArgumentNullException(nameof(integration));
    }

    public async Task<ExecutionActor> GetAsync(CancellationToken cancellationToken = default)
    {
        var user = await _users.GetCurrentUserAsync(cancellationToken);
        if (!user.IsAuthenticated || !user.HasUser || !user.HasDatabase)
            throw new UnauthorizedAccessException("An authenticated tenant user is required.");

        var project = await _projects.GetCurrentProjectAsync(cancellationToken);
        var accessAll = await _scope.CurrentUserHasAccessAllAsync(cancellationToken);
        var projectCodes = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

        if (project.HasProject && !project.IsAllProjects && !string.IsNullOrWhiteSpace(project.ProjectId))
        {
            var allowed = await _integration.UserCanAccessProjectAsync(
                user.DatabaseCode, user.UserId, project.ProjectId, cancellationToken);
            if (!allowed && !accessAll)
                throw new UnauthorizedAccessException("The selected project is outside the current user scope.");
            projectCodes.Add(project.ProjectId.Trim());
        }

        var displayName = !string.IsNullOrWhiteSpace(user.Email) ? user.Email : user.UserId;
        return new ExecutionActor(user.UserId, displayName, user.DatabaseCode, projectCodes, accessAll);
    }
}
