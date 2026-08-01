using SmartHouse.Modules.Security.Authorization.Interfaces;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources;

public sealed class ResourceRepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly ISecurityScopeService _securityScopeService;

    private const string ProjectSwitchingRightCode = "ProjectSwitching";

    public ResourceRepository(
        IDapperExecutor db,
        IProjectContextService projectContextService,
        ICurrentUserService currentUserService,
        IOnlineUserActionRightsService rightsService,
        ISecurityScopeService securityScopeService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _securityScopeService = securityScopeService ?? throw new ArgumentNullException(nameof(securityScopeService));
    }

    public async Task<IEnumerable<ResourceModel>> GetResourcesAsync(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
            return Array.Empty<ResourceModel>();

        var hasAccessAll = await _securityScopeService.CurrentUserHasAccessAllAsync(cancellationToken);

        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (hasAccessAll)
        {
            if (projectContext.HasProject && !projectContext.IsAllProjects)
            {
                return await GetResourcesByProjectAsync(
                    projectContext.ProjectId,
                    status,
                    cancellationToken);
            }

            return await GetAllResourcesAsync(
                status,
                cancellationToken);
        }

        var canUseProjectContext = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            ProjectSwitchingRightCode,
            UserAccessRight.View,
            cancellationToken);

        if (canUseProjectContext &&
            projectContext.HasProject &&
            !projectContext.IsAllProjects)
        {
            return await GetResourcesByProjectAsync(
                projectContext.ProjectId,
                status,
                cancellationToken);
        }

        var currentUserPrimaryKey = await GetUserPrimaryKeyByUserIdAsync(
            currentUser.UserId,
            cancellationToken);

        if (!currentUserPrimaryKey.HasValue || currentUserPrimaryKey.Value <= 0)
            return Array.Empty<ResourceModel>();

        return await GetChildResourcesAsync(
            currentUserPrimaryKey.Value,
            status,
            cancellationToken);
    }

    private async Task<int?> GetUserPrimaryKeyByUserIdAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT id
        FROM users
        WHERE userid = @UserId
        ORDER BY id DESC
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<int?>(
            sql,
            new { UserId = userId.Trim() },
            cancellationToken: cancellationToken);
    }

    private async Task<IEnumerable<ResourceModel>> GetAllResourcesAsync(
        string? status,
        CancellationToken cancellationToken)
    {
        var conditions = new List<string>();
        var parameters = new Dictionary<string, object?>();

        if (!string.IsNullOrWhiteSpace(status) && status != "All")
        {
            conditions.Add("r.resourcestatus = @Status");
            parameters["Status"] = status.Trim();
        }

        var whereClause = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : string.Empty;

        var sql = $"""
        SELECT
            CAST(r.resourceid AS CHAR) AS ResourceId,
            r.parentresourceid AS ParentResourceId,
            COALESCE(parent.fullname, parent.username, '') AS ParentResourceName,
            COALESCE(r.resourcename, '') AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            CAST(COALESCE(NULLIF(r.resourcecost, ''), '0') AS DECIMAL(18,2)) AS ResourceCost,
            CAST(COALESCE(NULLIF(r.maxunits, ''), '0') AS DECIMAL(18,2)) AS MaxUnits,
            COALESCE(r.resourceavailability, '') AS ResourceAvailability,
            COALESCE(r.resourcestatus, '') AS ResourceStatus,
            COALESCE(r.resourcelocation, '') AS ResourceLocation,
            COALESCE(r.projectcode, '') AS ProjectCode
        FROM resources r
        LEFT JOIN users parent
            ON parent.id = r.parentresourceid
        {whereClause}
        ORDER BY r.resourceid;
        """;

        return await _db.QueryAsync<ResourceModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    private async Task<IEnumerable<ResourceModel>> GetResourcesByProjectAsync(
        string projectCode,
        string? status,
        CancellationToken cancellationToken)
    {
        var conditions = new List<string>
        {
            "r.projectcode = @ProjectCode"
        };

        var parameters = new Dictionary<string, object?>
        {
            ["ProjectCode"] = projectCode
        };

        if (!string.IsNullOrWhiteSpace(status) && status != "All")
        {
            conditions.Add("r.resourcestatus = @Status");
            parameters["Status"] = status.Trim();
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var sql = $"""
        SELECT
            CAST(r.resourceid AS CHAR) AS ResourceId,
            r.parentresourceid AS ParentResourceId,
            COALESCE(parent.fullname, parent.username, '') AS ParentResourceName,
            COALESCE(r.resourcename, '') AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            CAST(COALESCE(NULLIF(r.resourcecost, ''), '0') AS DECIMAL(18,2)) AS ResourceCost,
            CAST(COALESCE(NULLIF(r.maxunits, ''), '0') AS DECIMAL(18,2)) AS MaxUnits,
            COALESCE(r.resourceavailability, '') AS ResourceAvailability,
            COALESCE(r.resourcestatus, '') AS ResourceStatus,
            COALESCE(r.resourcelocation, '') AS ResourceLocation,
            COALESCE(r.projectcode, '') AS ProjectCode
        FROM resources r
        LEFT JOIN users parent
            ON parent.id = r.parentresourceid
        {whereClause}
        ORDER BY r.resourceid;
        """;

        return await _db.QueryAsync<ResourceModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    private async Task<IEnumerable<ResourceModel>> GetChildResourcesAsync(
        int parentUserId,
        string? status,
        CancellationToken cancellationToken)
    {
        var conditions = new List<string>
        {
            "r.parentresourceid = @ParentUserId"
        };

        var parameters = new Dictionary<string, object?>
        {
            ["ParentUserId"] = parentUserId
        };

        if (!string.IsNullOrWhiteSpace(status) && status != "All")
        {
            conditions.Add("r.resourcestatus = @Status");
            parameters["Status"] = status.Trim();
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var sql = $"""
        SELECT
            CAST(r.resourceid AS CHAR) AS ResourceId,
            r.parentresourceid AS ParentResourceId,
            COALESCE(parent.fullname, parent.username, '') AS ParentResourceName,
            COALESCE(r.resourcename, '') AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            CAST(COALESCE(NULLIF(r.resourcecost, ''), '0') AS DECIMAL(18,2)) AS ResourceCost,
            CAST(COALESCE(NULLIF(r.maxunits, ''), '0') AS DECIMAL(18,2)) AS MaxUnits,
            COALESCE(r.resourceavailability, '') AS ResourceAvailability,
            COALESCE(r.resourcestatus, '') AS ResourceStatus,
            COALESCE(r.resourcelocation, '') AS ResourceLocation,
            COALESCE(r.projectcode, '') AS ProjectCode
        FROM resources r
        LEFT JOIN users parent
            ON parent.id = r.parentresourceid
        {whereClause}
        ORDER BY r.resourceid;
        """;

        return await _db.QueryAsync<ResourceModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    public async Task UpdateResourceAsync(
        ResourceModel resource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            UPDATE resources
            SET
                parentresourceid = @ParentResourceId,
                resourcename = @ResourceName,
                resourcetype = @ResourceType,
                resourcestatus = @ResourceStatus,
                resourceavailability = @ResourceAvailability,
                resourcecost = @ResourceCost,
                maxunits = @MaxUnits
            WHERE resourceid = @ResourceId
              AND projectcode = @ProjectCode;
            """;

        await _db.ExecuteAsync(sql, new
        {
            resource.ParentResourceId,
            resource.ResourceId,
            resource.ResourceName,
            resource.ResourceType,
            resource.ResourceStatus,
            resource.ResourceAvailability,
            resource.ResourceCost,
            resource.MaxUnits,
            ProjectCode = projectCode
        }, cancellationToken: cancellationToken);
    }

    public async Task<bool> DeleteResourceAsync(
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return false;

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            DELETE FROM resources
            WHERE resourceid = @ResourceId
              AND projectcode = @ProjectCode;
            """;

        var affectedRows = await _db.ExecuteAsync(sql, new
        {
            ResourceId = resourceId.Trim(),
            ProjectCode = projectCode
        }, cancellationToken: cancellationToken);

        return affectedRows > 0;
    }

    private async Task<string> GetRequiredSpecificProjectCodeAsync(
        CancellationToken cancellationToken)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
            throw new InvalidOperationException("Please select a specific project before performing this action.");

        return projectContext.ProjectId;
    }
}