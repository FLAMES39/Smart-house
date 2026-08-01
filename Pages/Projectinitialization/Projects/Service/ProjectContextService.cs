using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Pages.Projectinitialization.Projects.Service
{
    public sealed class ProjectContextService : IProjectContextService
    {
        private readonly IDapperExecutor _db;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<ProjectContextService> _logger;

        public ProjectContextService(
            IDapperExecutor db,
            ICurrentUserService currentUserService,
            ILogger<ProjectContextService> logger)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<CurrentProjectContext> GetCurrentProjectAsync(CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            const string sql = """
                SELECT
                    upc.projectid AS ProjectId,
                    CASE
                        WHEN upc.isallprojects = 1 THEN 'All Projects'
                        ELSE COALESCE(p.projectname, '')
                    END AS ProjectName,
                    upc.isallprojects AS IsAllProjects
                FROM userprojectcontext upc
                LEFT JOIN projects p
                    ON p.projectid = upc.projectid
                WHERE upc.userid = @UserId
                  AND upc.databasecode = @DatabaseCode
                ORDER BY upc.updatedat DESC, upc.autonumber DESC
                LIMIT 1;
                """;

            var context = await _db.QueryFirstOrDefaultAsync<CurrentProjectContext>(
                sql,
                new
                {
                    currentUser.UserId,
                    currentUser.AppCode,
                    currentUser.DatabaseCode
                },
                cancellationToken: cancellationToken);

            return context ?? new CurrentProjectContext();
        }

        public async Task SetCurrentProjectAsync(string projectId,CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(projectId))
                throw new ArgumentException("Project id is required.", nameof(projectId));

            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);
            var normalizedProjectId = projectId.Trim();

            var isAllProjects = string.Equals(
                normalizedProjectId,
                CurrentProjectContext.AllProjectsCode,
                StringComparison.OrdinalIgnoreCase);

            if (!isAllProjects)
                await EnsureProjectExistsAsync(normalizedProjectId, cancellationToken);

            const string sql = """
            INSERT INTO userprojectcontext
            (
                userid,
                databasecode,
                projectid,
                isallprojects,
                updatedat
            )
            VALUES
            (
                @UserId,
                @DatabaseCode,
                @ProjectId,
                @IsAllProjects,
                UTC_TIMESTAMP()
            )
            ON DUPLICATE KEY UPDATE
                projectid = @ProjectId,
                isallprojects = @IsAllProjects,
                updatedat = UTC_TIMESTAMP();
            """;

            await _db.ExecuteAsync(
                sql,
                new
                {
                    currentUser.UserId,
                    currentUser.AppCode,
                    currentUser.DatabaseCode,
                    ProjectId = isAllProjects
                        ? CurrentProjectContext.AllProjectsCode
                        : normalizedProjectId,
                    IsAllProjects = isAllProjects ? 1 : 0
                },
                cancellationToken: cancellationToken);

            _logger.LogInformation(
                "Project context changed. UserId: {UserId}, ProjectId: {ProjectId}, IsAllProjects: {IsAllProjects}",
                currentUser.UserId,
                normalizedProjectId,
                isAllProjects);
        }

        public async Task ClearCurrentProjectAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            const string sql = """
                DELETE FROM userprojectcontext
                WHERE userid = @UserId
                  AND databasecode = @DatabaseCode;
                """;

            await _db.ExecuteAsync(
                sql,
                new
                {
                    currentUser.UserId,
                    currentUser.DatabaseCode
                },
                cancellationToken: cancellationToken);
        }
        public async Task<CurrentProjectSummary> GetCurrentProjectSummaryAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);
            var context = await GetCurrentProjectAsync(cancellationToken);

            if (!context.HasProject)
                return new CurrentProjectSummary();

            if (context.IsAllProjects)
            {
                const string allSql = """
                    SELECT
                        '__ALL__' AS ProjectId,
                        'All Projects' AS ProjectName,
                        1 AS IsAllProjects,
                        'Portfolio' AS Status,
                        ROUND(COALESCE(AVG(CAST(NULLIF(p.progress, '') AS DECIMAL(18,2))), 0), 2) AS Progress,
                        MIN(p.startdate) AS StartDate,
                        MAX(p.enddate) AS EndDate,

                        COALESCE(taskStats.TotalTasks, 0) AS TotalTasks,
                        COALESCE(taskStats.CompletedTasks, 0) AS CompletedTasks,
                        COALESCE(taskStats.DelayedTasks, 0) AS DelayedTasks,

                        COALESCE(resourceStats.TotalResources, 0) AS TotalResources,

                        COALESCE(SUM(CAST(NULLIF(p.projectbudget, '') AS DECIMAL(18,2))), 0) AS ProjectBudget,
                        COALESCE(taskStats.EstimatedCost, 0) AS EstimatedCost,

                        upc.updatedat AS LastSwitchedOn
                    FROM projects p
                    LEFT JOIN
                    (
                        SELECT
                            COUNT(*) AS TotalTasks,
                            SUM(
                                CASE
                                    WHEN LOWER(COALESCE(status, '')) IN ('completed', 'complete', 'done')
                                    THEN 1 ELSE 0
                                END
                            ) AS CompletedTasks,
                            SUM(
                                CASE
                                    WHEN enddate < CURDATE()
                                     AND COALESCE(CAST(NULLIF(progress, '') AS DECIMAL(18,2)), 0) < 100
                                    THEN 1 ELSE 0
                                END
                            ) AS DelayedTasks,
                            COALESCE(SUM(CAST(NULLIF(baselinecost, '') AS DECIMAL(18,2))), 0) AS EstimatedCost
                        FROM tasks
                    ) taskStats ON 1 = 1
                    LEFT JOIN
                    (
                        SELECT
                            COUNT(DISTINCT resourceid) AS TotalResources
                        FROM resources
                    ) resourceStats ON 1 = 1
                    LEFT JOIN userprojectcontext upc
                        ON upc.userid = @UserId
                       AND upc.databasecode = @DatabaseCode
                    WHERE COALESCE(p.projectid, '') <> ''
                    GROUP BY
                        taskStats.TotalTasks,
                        taskStats.CompletedTasks,
                        taskStats.DelayedTasks,
                        taskStats.EstimatedCost,
                        resourceStats.TotalResources,
                        upc.updatedat;
                    """;

                return await _db.QueryFirstOrDefaultAsync<CurrentProjectSummary>(
                    allSql,
                    new
                    {
                        currentUser.UserId,
                        currentUser.DatabaseCode
                    },
                    cancellationToken: cancellationToken) ?? new CurrentProjectSummary();
            }

            const string sql = """
                SELECT
                    p.projectid AS ProjectId,
                    p.projectname AS ProjectName,
                    0 AS IsAllProjects,
                    p.status AS Status,
                    COALESCE(CAST(NULLIF(p.progress, '') AS DECIMAL(18,2)), 0) AS Progress,
                    p.startdate AS StartDate,
                    p.enddate AS EndDate,

                    COALESCE(taskStats.TotalTasks, 0) AS TotalTasks,
                    COALESCE(taskStats.CompletedTasks, 0) AS CompletedTasks,
                    COALESCE(taskStats.DelayedTasks, 0) AS DelayedTasks,

                    COALESCE(resourceStats.TotalResources, 0) AS TotalResources,

                    COALESCE(CAST(NULLIF(p.projectbudget, '') AS DECIMAL(18,2)), 0) AS ProjectBudget,
                    COALESCE(taskStats.EstimatedCost, 0) AS EstimatedCost,

                    upc.updatedat AS LastSwitchedOn
                FROM projects p
                LEFT JOIN
                (
                    SELECT
                        projectid,
                        COUNT(*) AS TotalTasks,
                        SUM(
                            CASE
                                WHEN LOWER(COALESCE(status, '')) IN ('completed', 'complete', 'done')
                                THEN 1 ELSE 0
                            END
                        ) AS CompletedTasks,
                        SUM(
                            CASE
                                WHEN enddate < CURDATE()
                                 AND COALESCE(CAST(NULLIF(progress, '') AS DECIMAL(18,2)), 0) < 100
                                THEN 1 ELSE 0
                            END
                        ) AS DelayedTasks,
                        COALESCE(SUM(CAST(NULLIF(baselinecost, '') AS DECIMAL(18,2))), 0) AS EstimatedCost
                    FROM tasks
                    WHERE projectid = @ProjectId
                    GROUP BY projectid
                ) taskStats
                    ON taskStats.projectid = p.projectid
                LEFT JOIN
                (
                    SELECT
                        projectcode,
                        COUNT(DISTINCT resourceid) AS TotalResources
                    FROM resources
                    WHERE projectcode = @ProjectId
                    GROUP BY projectcode
                ) resourceStats
                    ON resourceStats.projectcode = p.projectid
                LEFT JOIN userprojectcontext upc
                    ON upc.userid = @UserId
                   AND upc.databasecode = @DatabaseCode
                WHERE p.projectid = @ProjectId
                LIMIT 1;
                """;

            return await _db.QueryFirstOrDefaultAsync<CurrentProjectSummary>(
                sql,
                new
                {
                    ProjectId = context.ProjectId,
                    currentUser.UserId,
                    currentUser.DatabaseCode
                },
                cancellationToken: cancellationToken) ?? new CurrentProjectSummary();
        }
        private async Task EnsureProjectExistsAsync(string projectId,CancellationToken cancellationToken)
        {
            const string sql = """
            SELECT COUNT(1)
            FROM projects
            WHERE projectid = @ProjectId;
            """;

            var count = await _db.ExecuteScalarAsync<int>(
                sql,
                new { ProjectId = projectId },
                cancellationToken: cancellationToken);

            if (count <= 0)
                throw new InvalidOperationException("The selected project does not exist.");
        }

        private async Task<CurrentUserContext> GetAuthenticatedUserAsync(
            CancellationToken cancellationToken)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                throw new UnauthorizedAccessException("The current user is not authenticated.");

            if (!currentUser.HasDatabase)
                throw new InvalidOperationException("The current user's database context is missing.");

            return currentUser;
        }
    }
}
