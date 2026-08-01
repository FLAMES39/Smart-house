//using Dapper;
//using MySqlConnector;
//using SmartHouse.Modules.Security.Database.Interface;
//using SmartHouse.Pages.Projectinitialization.Projects.Interface;
//using SmartHouse.Pages.Projectinitialization.Resources;
//using SmartHouse.Pages.Projectinitialization.Tasks;
//using SmartHouse.Pages.PublicClass;
//using System.Data;
//using System.Reflection;
//using System.Threading.Tasks;
//using static SmartHouse.Pages.Projectinitialization.Resources.Newresource;
//using static SmartHouse.Pages.Projectinitialization.Tasks.Newtask;

//public class Addnewresourcerepository
//{
//    private readonly string _connectionString;
//	private readonly string SelectedProjectcode;
//	private readonly PublicClass publicClassInstance = new();

//	public Addnewresourcerepository(string connectionString)
//    {
//        _connectionString = connectionString;
//		SelectedProjectcode = publicClassInstance.GetSelectedProjectcode();
//	}

//    private IDbConnection Connection => new MySqlConnection(_connectionString);

//    public async Task SaveResourceAsync(ResourceDetails addresource)
//    {
//        using (var dbConnection = Connection)
//        {
//            string query = @"INSERT INTO Resources
//                             (resourceid, resourcename, resourcedescription, resourcecost, resourcelocation,resourcetype,resourceavailability,resourcestatus, contactname, contactemail, phoneno,contactid,role,company,notes,maxunits,projectcode)
//                             VALUES (@ResourceID, @ResourceName, @ResourceDescription, @ResourceCost, @ResourceLocation,@ResourceType,@ResourceAvailability,@ResourceStatus, @ContactName, @EmailID, @PhoneNumber,@ContactId,@Role,@Company,@Notes,@MaxUnits,@ProjectCode)";
              
//            var parameters = new
//            {
//                ResourceID = addresource.ResourceID,
//                ResourceName = addresource.ResourceName,
//                ResourceDescription = addresource.ResourceDescription,
//                ResourceCost = addresource.ResourceCost,
//                ResourceLocation = addresource.ResourceLocation,
//                ResourceType= addresource.ResourceType,
//                ResourceAvailability= addresource.ResourceAvailability,
//                ResourceStatus= addresource.ResourceStatus,
//                ContactName= addresource.ContactName,
//                ContactId = addresource.ContactId,
//                EmailID= addresource.EmailID,
//                PhoneNumber= addresource.PhoneNumber,
//                Role= addresource.Role,
//                Company= addresource.Company,
//                Notes= addresource.Notes,
//                //ResourceMaxUnits = addresource.MaxUnits,
//                ProjectCode = SelectedProjectcode,
//                MaxUnits = addresource.MaxUnits
//            };

//            await dbConnection.ExecuteAsync(query, parameters);
//        }
//    }
//    public async Task<IEnumerable<ResourceIDModel>> FetchResourceListFromDatabaseAsync()
//    {
//        using (IDbConnection db = new MySqlConnection(_connectionString))
//        {
//            string sqlQuery = "select resourceid, resourcename FROM resources where projectcode=@projectcode";
//            return await db.QueryAsync<ResourceIDModel>(sqlQuery, new { ProjectCode = SelectedProjectcode });
//        }
//    }
//}



using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using static SmartHouse.Pages.Projectinitialization.Resources.Newresource;

public sealed class Addnewresourcerepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;

    public Addnewresourcerepository(
        IDapperExecutor db,
        IProjectContextService projectContextService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
    }

    public async Task SaveResourceAsync(
        ResourceDetails addresource,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addresource);

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        if (addresource.ParentResourceId.HasValue &&
            addresource.ParentResourceId.Value.ToString() == addresource.ResourceID)
        {
            throw new InvalidOperationException("A resource cannot report to itself.");
        }

        const string sql = """
        INSERT INTO resources
        (
            resourceid,
            parentresourceid,
            resourcename,
            resourcedescription,
            resourcecost,
            resourcelocation,
            resourcetype,
            resourceavailability,
            resourcestatus,
            contactname,
            contactemail,
            phoneno,
            contactid,
            role,
            company,
            notes,
            maxunits,
            projectcode
        )
        VALUES
        (
            @ResourceID,
            @ParentResourceId,
            @ResourceName,
            @ResourceDescription,
            @ResourceCost,
            @ResourceLocation,
            @ResourceType,
            @ResourceAvailability,
            @ResourceStatus,
            @ContactName,
            @EmailID,
            @PhoneNumber,
            @ContactId,
            @Role,
            @Company,
            @Notes,
            @MaxUnits,
            @ProjectCode
        );
        """;

        await _db.ExecuteAsync(sql, new
        {
            addresource.ResourceID,
            addresource.ParentResourceId,
            addresource.ResourceName,
            addresource.ResourceDescription,
            addresource.ResourceCost,
            addresource.ResourceLocation,
            addresource.ResourceType,
            addresource.ResourceAvailability,
            addresource.ResourceStatus,
            addresource.ContactName,
            addresource.EmailID,
            addresource.PhoneNumber,
            addresource.ContactId,
            addresource.Role,
            addresource.Company,
            addresource.Notes,
            addresource.MaxUnits,
            ProjectCode = projectCode
        }, cancellationToken: cancellationToken);
    }
    public async Task<IEnumerable<ResourceIDModel>> FetchResourceListFromDatabaseAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
            return Array.Empty<ResourceIDModel>();

        const string sql = """
        SELECT
            resourceid,
            resourcename
        FROM resources
        WHERE projectcode = @ProjectCode
        ORDER BY resourceid;
        """;

        return await _db.QueryAsync<ResourceIDModel>(
            sql,
            new { ProjectCode = projectContext.ProjectId },
            cancellationToken: cancellationToken);
    }
    public async Task<IReadOnlyList<ResourceParentOption>> FetchParentResourceOptionsAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
        SELECT
            u.id AS ResourceId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), CONCAT('User ', u.userid)) AS ResourceName,
            COALESCE(u.email, '') AS Email
        FROM users u
        WHERE u.isactive = 1
          AND u.userid REGEXP '^[0-9]+$'
        ORDER BY u.fullname, u.userid;
        """;

        var rows = await _db.QueryAsync<ResourceParentOption>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task SaveResourceWithScopeAsync(
    ResourceDetails addresource,
    string projectCode,
    int? parentUserId,
    CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(addresource);

        if (string.IsNullOrWhiteSpace(projectCode))
            throw new InvalidOperationException("Project code is required before creating this resource.");

        const string sql = """
        INSERT INTO resources
        (
            resourceid,
            parentresourceid,
            resourcename,
            resourcedescription,
            resourcecost,
            resourcelocation,
            resourcetype,
            resourceavailability,
            resourcestatus,
            contactname,
            contactemail,
            phoneno,
            contactid,
            role,
            company,
            notes,
            maxunits,
            projectcode
        )
        VALUES
        (
            @ResourceID,
            @ParentResourceId,
            @ResourceName,
            @ResourceDescription,
            @ResourceCost,
            @ResourceLocation,
            @ResourceType,
            @ResourceAvailability,
            @ResourceStatus,
            @ContactName,
            @EmailID,
            @PhoneNumber,
            @ContactId,
            @Role,
            @Company,
            @Notes,
            @MaxUnits,
            @ProjectCode
        );
        """;

        await _db.ExecuteAsync(sql, new
        {
            ResourceID = addresource.ResourceID?.Trim(),
            ParentResourceId = parentUserId,
            addresource.ResourceName,
            addresource.ResourceDescription,
            addresource.ResourceCost,
            addresource.ResourceLocation,
            addresource.ResourceType,
            addresource.ResourceAvailability,
            addresource.ResourceStatus,
            addresource.ContactName,
            addresource.EmailID,
            addresource.PhoneNumber,
            addresource.ContactId,
            addresource.Role,
            addresource.Company,
            addresource.Notes,
            addresource.MaxUnits,
            ProjectCode = projectCode.Trim()
        }, cancellationToken: cancellationToken);
    }
    public async Task<int?> GetUserPrimaryKeyByUserIdAsync(
    string userId,
    CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return null;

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

    public async Task<string?> GetAssignedProjectCodeForResourceAsync(
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(resourceId))
            return null;

        const string sql = """
        SELECT projectcode
        FROM resources
        WHERE resourceid = @ResourceId
          AND projectcode IS NOT NULL
          AND TRIM(projectcode) <> ''
        ORDER BY autonumber DESC
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<string?>(
            sql,
            new { ResourceId = resourceId.Trim() },
            cancellationToken: cancellationToken);
    }

    public async Task<int> GetNextResourceIdAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
        SELECT GREATEST(
            COALESCE((
                SELECT MAX(CAST(resourceid AS UNSIGNED))
                FROM resources
                WHERE resourceid REGEXP '^[0-9]+$'
            ), 0),
            COALESCE((
                SELECT MAX(CAST(userid AS UNSIGNED))
                FROM users
                WHERE userid REGEXP '^[0-9]+$'
            ), 0)
        ) + 1;
        """;

        return await _db.ExecuteScalarAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);
    }
    public async Task UpdateProvisionedResourceScopeAsync(
        ResourceDetails resource,
        string projectCode,
        int? parentUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (string.IsNullOrWhiteSpace(resource.ResourceID))
            throw new InvalidOperationException("Resource ID is required.");

        if (string.IsNullOrWhiteSpace(projectCode))
            throw new InvalidOperationException("Project code is required.");

        const string sql = """
        UPDATE resources
        SET
            parentresourceid = @ParentResourceId,
            projectcode = @ProjectCode,
            resourcename = @ResourceName,
            resourcedescription = @ResourceDescription,
            resourcecost = @ResourceCost,
            resourcelocation = @ResourceLocation,
            resourcetype = @ResourceType,
            resourceavailability = @ResourceAvailability,
            resourcestatus = @ResourceStatus,
            contactname = @ContactName,
            contactemail = @EmailID,
            phoneno = @PhoneNumber,
            contactid = @ContactId,
            role = @Role,
            company = @Company,
            notes = @Notes,
            maxunits = @MaxUnits
        WHERE resourceid = @ResourceID;
        """;

        await _db.ExecuteAsync(sql, new
        {
            ResourceID = resource.ResourceID.Trim(),
            ParentResourceId = parentUserId,
            ProjectCode = projectCode.Trim(),
            resource.ResourceName,
            resource.ResourceDescription,
            resource.ResourceCost,
            resource.ResourceLocation,
            resource.ResourceType,
            resource.ResourceAvailability,
            resource.ResourceStatus,
            resource.ContactName,
            resource.EmailID,
            resource.PhoneNumber,
            resource.ContactId,
            resource.Role,
            resource.Company,
            resource.Notes,
            resource.MaxUnits
        }, cancellationToken: cancellationToken);
    }
    private async Task<string> GetRequiredSpecificProjectCodeAsync(
        CancellationToken cancellationToken)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
            throw new InvalidOperationException("Please select a specific project before adding a resource.");

        return projectContext.ProjectId;
    }
}