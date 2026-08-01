using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Modules.Workflow.Model;

namespace SmartHouse.Modules.Workflow.Service;

public class WorkflowService : IWorkflowService
{
    private const string WorkflowTable = "workflow";
    private const string UsersTable = "users";

    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<WorkflowService> _logger;

    public WorkflowService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        ILogger<WorkflowService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<WorkflowDefinition?> GetActiveWorkflowAsync(string flowTypeCode)
    {
        var currentUser = await GetCurrentUserAsync();
        var normalizedFlowType = NormalizeRequired(flowTypeCode, nameof(flowTypeCode));

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                workflowcode AS WorkflowCode,
                workflowdsc AS WorkflowName,
                flowtypecode AS FlowTypeCode,
                databasecode AS DatabaseCode,
                level1role AS Level1Role,
                level2role AS Level2Role,
                level3role AS Level3Role,
                level4role AS Level4Role,
                level5role AS Level5Role,
                isactive AS IsActive
            FROM workflow
            WHERE flowtypecode = @FlowTypeCode
              AND isactive = 1
              AND (
                    databasecode = @DatabaseCode
                    OR databasecode IS NULL
                    OR databasecode = ''
                  )
            ORDER BY
                CASE WHEN databasecode = @DatabaseCode THEN 0 ELSE 1 END,
                autonumber DESC
            LIMIT 1;
            """;

        var workflow = await _db.QueryFirstOrDefaultAsync<WorkflowDefinition>(
            sql,
            new
            {
                FlowTypeCode = normalizedFlowType,
                DatabaseCode = currentUser.DatabaseCode
            });

        if (workflow is null)
        {
            _logger.LogWarning(
                "No active workflow found. FlowTypeCode: {FlowTypeCode}, DatabaseCode: {DatabaseCode}",
                normalizedFlowType,
                currentUser.DatabaseCode);
        }

        return workflow;
    }

    public async Task<WorkflowDefinition?> GetWorkflowByCodeAsync(string workflowCode)
    {
        var currentUser = await GetCurrentUserAsync();
        var normalizedWorkflowCode = NormalizeRequired(workflowCode, nameof(workflowCode));

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                workflowcode AS WorkflowCode,
                workflowdsc AS WorkflowName,
                flowtypecode AS FlowTypeCode,
                databasecode AS DatabaseCode,
                level1role AS Level1Role,
                level2role AS Level2Role,
                level3role AS Level3Role,
                level4role AS Level4Role,
                level5role AS Level5Role,
                isactive AS IsActive
            FROM workflow
            WHERE workflowcode = @WorkflowCode
              AND (
                    databasecode = @DatabaseCode
                    OR databasecode IS NULL
                    OR databasecode = ''
                  )
            ORDER BY
                CASE WHEN databasecode = @DatabaseCode THEN 0 ELSE 1 END,
                autonumber DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<WorkflowDefinition>(
            sql,
            new
            {
                WorkflowCode = normalizedWorkflowCode,
                DatabaseCode = currentUser.DatabaseCode
            });
    }

    public async Task<IReadOnlyList<WorkflowDefinition>> GetWorkflowsByRoleAsync(
        string flowTypeCode,
        string roleCode)
    {
        var currentUser = await GetCurrentUserAsync();

        var normalizedFlowType = NormalizeRequired(flowTypeCode, nameof(flowTypeCode));
        var normalizedRoleCode = NormalizeRequired(roleCode, nameof(roleCode));

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                workflowcode AS WorkflowCode,
                workflowdsc AS WorkflowName,
                flowtypecode AS FlowTypeCode,
                databasecode AS DatabaseCode,
                level1role AS Level1Role,
                level2role AS Level2Role,
                level3role AS Level3Role,
                level4role AS Level4Role,
                level5role AS Level5Role,
                isactive AS IsActive
            FROM workflow
            WHERE flowtypecode = @FlowTypeCode
              AND isactive = 1
              AND (
                    level1role = @RoleCode
                    OR level2role = @RoleCode
                    OR level3role = @RoleCode
                    OR level4role = @RoleCode
                    OR level5role = @RoleCode
                  )
              AND (
                    databasecode = @DatabaseCode
                    OR databasecode IS NULL
                    OR databasecode = ''
                  )
            ORDER BY autonumber DESC;
            """;

        var rows = await _db.QueryAsync<WorkflowDefinition>(
            sql,
            new
            {
                FlowTypeCode = normalizedFlowType,
                RoleCode = normalizedRoleCode,
                DatabaseCode = currentUser.DatabaseCode
            });

        return rows.ToList();
    }

    public async Task<bool> WorkflowContainsRoleAsync(string workflowCode, string roleCode)
    {
        var workflow = await GetWorkflowByCodeAsync(workflowCode);

        if (workflow is null)
            return false;

        return workflow.RoleLevels.Any(role =>
            string.Equals(role, roleCode, StringComparison.OrdinalIgnoreCase));
    }

    public async Task<int> GetRoleLevelAsync(string workflowCode, string roleCode)
    {
        var workflow = await GetRequiredWorkflowAsync(workflowCode);
        var normalizedRoleCode = NormalizeRequired(roleCode, nameof(roleCode));

        for (var index = 0; index < workflow.RoleLevels.Count; index++)
        {
            if (string.Equals(
                    workflow.RoleLevels[index],
                    normalizedRoleCode,
                    StringComparison.OrdinalIgnoreCase))
            {
                return index + 1;
            }
        }

        throw new UnauthorizedAccessException(
            "The supplied role does not exist in this workflow.");
    }

    public async Task<string?> GetNextRoleAsync(string workflowCode, string currentRoleCode)
    {
        var workflow = await GetRequiredWorkflowAsync(workflowCode);
        var currentLevel = await GetRoleLevelAsync(workflowCode, currentRoleCode);

        return workflow.RoleLevels
            .Skip(currentLevel)
            .FirstOrDefault(role => !string.IsNullOrWhiteSpace(role));
    }

    public async Task<string> GetCurrentUserWorkflowRoleCodeAsync()
    {
        var currentUser = await GetCurrentUserAsync();

        const string sql = """
            SELECT workflowrolecode
            FROM users
            WHERE userid = @UserId
              AND appcode = @AppCode
            LIMIT 1;
            """;

        var roleCode = await _db.QueryFirstOrDefaultAsync<string>(  
            sql,
            new
            {
                currentUser.UserId,
                currentUser.AppCode
            });

        if (string.IsNullOrWhiteSpace(roleCode))
        {
            throw new UnauthorizedAccessException(
                "You are not assigned any workflow role.");
        }

        return roleCode.Trim();
    }

    private async Task<WorkflowDefinition> GetRequiredWorkflowAsync(string workflowCode)
    {
        var workflow = await GetWorkflowByCodeAsync(workflowCode);

        if (workflow is null)
            throw new InvalidOperationException($"Workflow '{workflowCode}' was not found.");

        return workflow;
    }

    private async Task<CurrentUserContext> GetCurrentUserAsync()
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync();

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        if (!currentUser.HasDatabase)
            throw new InvalidOperationException("The current user's database context is missing.");

        return currentUser;
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value.Trim();
    }
}