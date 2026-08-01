using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services
{
    public sealed class ResourceScopeResolver : IResourceScopeResolver
    {
        private readonly ICurrentUserService _currentUserService;
        private readonly PermissionHelper _permissionHelper;
        private readonly IDapperExecutor _db;
        private readonly ILogger<ResourceScopeResolver> _logger;

        public ResourceScopeResolver(
            ICurrentUserService currentUserService,
            PermissionHelper permissionHelper,
            IDapperExecutor db,
            ILogger<ResourceScopeResolver> logger)
        {
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _permissionHelper = permissionHelper ?? throw new ArgumentNullException(nameof(permissionHelper));
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<ResourceScopeContext> ResolveAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            {
                return new ResourceScopeContext
                {
                    IsAuthenticated = false,
                    CanViewFullDashboard = false
                };
            }

            var canViewFullDashboard = await _permissionHelper.HasPermissionAsync(
                "dashboard",
                UserAccessRight.View,
                cancellationToken);

            if (!int.TryParse(currentUser.UserId, out var currentResourceId))
            {
                _logger.LogWarning(
                    "Current user id is not numeric and cannot be resolved as a resource. UserId: {UserId}",
                    currentUser.UserId);

                return new ResourceScopeContext
                {
                    IsAuthenticated = true,
                    CanViewFullDashboard = canViewFullDashboard,
                    CurrentResourceId = 0,
                    VisibleResourceIds = Array.Empty<int>()
                };
            }

            var visibleResourceIds = await LoadResourceHierarchyAsync(
                currentResourceId,
                cancellationToken);

            return new ResourceScopeContext
            {
                IsAuthenticated = true,
                CanViewFullDashboard = canViewFullDashboard,
                CurrentResourceId = currentResourceId,
                VisibleResourceIds = visibleResourceIds
            };
        }

        private async Task<IReadOnlyList<int>> LoadResourceHierarchyAsync(
            int rootResourceId,
            CancellationToken cancellationToken)
        {
            var visible = new HashSet<int> { rootResourceId };
            var currentLevel = new List<int> { rootResourceId };

            const int maxDepth = 25;

            for (var depth = 0; depth < maxDepth && currentLevel.Count > 0; depth++)
            {
                const string sql = """
                SELECT DISTINCT resourceid
                FROM resources
                WHERE parentresourceid IN @ParentResourceIds
                  AND resourceid IS NOT NULL;
                """;

                var children = (await _db.QueryAsync<int>(
                    sql,
                    new { ParentResourceIds = currentLevel },
                    cancellationToken: cancellationToken)).ToList();

                currentLevel.Clear();

                foreach (var childId in children)
                {
                    if (childId <= 0)
                        continue;

                    if (visible.Add(childId))
                        currentLevel.Add(childId);
                }
            }

            return visible.OrderBy(x => x).ToList();
        }
    }
}
