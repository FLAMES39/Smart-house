using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Pages.Projectinitialization.Projects.Service
{
    public sealed class ProjectSwitchingService : IProjectSwitchingService
    {
        private const string ProjectSwitchingRightCode = "ProjectSwitching";

        private readonly IDapperExecutor _db;
        private readonly ICurrentUserService _currentUserService;
        private readonly PermissionHelper _permissionHelper;

        public ProjectSwitchingService(
            IDapperExecutor db,
            ICurrentUserService currentUserService,
            PermissionHelper permissionHelper)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _permissionHelper = permissionHelper ?? throw new ArgumentNullException(nameof(permissionHelper));
        }

        public async Task<bool> CanCurrentUserSwitchProjectAsync(CancellationToken cancellationToken = default)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                return false;

            var isAdminSwitcher = await UserHasProjectSwitchingApproveRightAsync(cancellationToken);

            if (isAdminSwitcher)
                return true;

            var assignedProjectCount = await GetAssignedProjectCountAsync(
                currentUser.UserId,
                cancellationToken);

            return assignedProjectCount > 1;
        }
        public async Task<IReadOnlyList<SwitchableProjectModel>> GetSwitchableProjectsAsync(CancellationToken cancellationToken = default)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                return Array.Empty<SwitchableProjectModel>();

            var isAdminSwitcher = await UserHasProjectSwitchingApproveRightAsync(cancellationToken);

            if (isAdminSwitcher)
                return await GetAllProjectsForAdminAsync(cancellationToken);

            return await GetAssignedProjectsForResourceAsync(
                currentUser.UserId,
                cancellationToken);
        }
        private async Task<bool> UserHasProjectSwitchingApproveRightAsync(CancellationToken cancellationToken)
        {
            return await _permissionHelper.HasPermissionAsync(
                ProjectSwitchingRightCode,
                UserAccessRight.Approve,
                cancellationToken);
        }

        private async Task<IReadOnlyList<SwitchableProjectModel>> GetAllProjectsForAdminAsync(CancellationToken cancellationToken)
        {
            const string sql = """
            SELECT
                projectid AS ProjectId,
                projectname AS ProjectName,
                0 AS IsAllProjects
            FROM projects
            WHERE COALESCE(projectid, '') <> ''
            ORDER BY projectname;
            """;

            var projects = (await _db.QueryAsync<SwitchableProjectModel>(
                sql,
                new { },
                cancellationToken: cancellationToken)).ToList();

            projects.Insert(0, new SwitchableProjectModel
            {
                ProjectId = CurrentProjectContext.AllProjectsCode,
                ProjectName = "All Projects",
                IsAllProjects = true
            });

            return projects;
        }

        private async Task<IReadOnlyList<SwitchableProjectModel>> GetAssignedProjectsForResourceAsync(string userId,CancellationToken cancellationToken)
        {
            if (!int.TryParse(userId, out var resourceId))
                return Array.Empty<SwitchableProjectModel>();

            const string sql = """
            SELECT DISTINCT
                p.projectid AS ProjectId,
                p.projectname AS ProjectName,
                0 AS IsAllProjects
            FROM resources r
            INNER JOIN projects p
                ON p.projectid = r.projectcode
            WHERE r.resourceid = @ResourceId
              AND COALESCE(r.projectcode, '') <> ''
            ORDER BY p.projectname;
            """;

            var projects = await _db.QueryAsync<SwitchableProjectModel>(
                sql,
                new { ResourceId = resourceId },
                cancellationToken: cancellationToken);

            return projects.ToList();
        }

        private async Task<int> GetAssignedProjectCountAsync(string userId,CancellationToken cancellationToken)
        {
            if (!int.TryParse(userId, out var resourceId))
                return 0;

            const string sql = """
            SELECT COUNT(DISTINCT projectcode)
            FROM resources
            WHERE resourceid = @ResourceId
              AND COALESCE(projectcode, '') <> '';
            """;

            return await _db.ExecuteScalarAsync<int>(
                sql,
                new { ResourceId = resourceId },
                cancellationToken: cancellationToken);
        }

        private async Task<CurrentUserContext> GetAuthenticatedUserAsync(
            CancellationToken cancellationToken)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                throw new UnauthorizedAccessException("The current user is not authenticated.");

            return currentUser;
        }
    }
}
