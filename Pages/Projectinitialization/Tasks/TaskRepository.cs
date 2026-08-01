using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.Shared.Models;

public sealed class TaskRepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;

    public TaskRepository(
        IDapperExecutor db,
        IProjectContextService projectContextService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
    }

    public async Task<IEnumerable<TaskModel>> GetTasksAsync(
        string? status = null,
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TaskModel>();

        var conditions = new List<string>();
        var parameters = new Dictionary<string, object?>();

        if (!projectContext.IsAllProjects)
        {
            conditions.Add("projectid = @ProjectCode");
            parameters["ProjectCode"] = projectContext.ProjectId;
        }

        if (!string.IsNullOrWhiteSpace(status) &&
            !string.Equals(status, "All", StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(status, "All Tasks", StringComparison.OrdinalIgnoreCase))
        {
            conditions.Add("status = @Status");
            parameters["Status"] = status.Trim();
        }

        var whereClause = conditions.Count > 0
            ? "WHERE " + string.Join(" AND ", conditions)
            : string.Empty;

        var sql = $"""
            SELECT
                id AS Id,
                projectid AS ProjectCode,
                name AS Name,
                priority AS Priority,
                status AS Status,
                COALESCE(baselineduration, 0) AS BaselineDuration,
                baselinestartdate AS BaselineStartDate,
                baselineenddate AS BaselineEndDate,
                startdate AS StartDate,
                enddate AS EndDate,
                COALESCE(progress, '0') AS Progress,
                CASE
                    WHEN parentid IS NULL OR TRIM(parentid) = '' OR TRIM(parentid) = '0'
                    THEN NULL
                    ELSE TRIM(parentid)
                END AS Parentid,
                COALESCE(tasktype, 'Non-Fixed') AS TaskType,
                COALESCE(predecessor, '') AS Predecessor,
                COALESCE(baselinecost, 0) AS BaselineCost,
                COALESCE(notes, '') AS Notes
            FROM tasks
            {whereClause}
            ORDER BY CAST(id AS UNSIGNED), id;
            """;

        return await _db.QueryAsync<TaskModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<TaskModel>> GetTasksForProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                id AS Id,
                projectid AS ProjectCode,
                name AS Name,
                priority AS Priority,
                status AS Status,
                COALESCE(baselineduration, 0) AS BaselineDuration,
                baselinestartdate AS BaselineStartDate,
                baselineenddate AS BaselineEndDate,
                startdate AS StartDate,
                enddate AS EndDate,
                COALESCE(progress, '0') AS Progress,
                CASE
                WHEN parentid IS NULL OR TRIM(parentid) = '' OR TRIM(parentid) = '0'
                THEN NULL
                ELSE TRIM(parentid)
                END AS Parentid,
                COALESCE(tasktype, 'Non-Fixed') AS TaskType,
                COALESCE(predecessor, '') AS Predecessor,
                COALESCE(baselinecost, 0) AS BaselineCost,
                COALESCE(notes, '') AS Notes
            FROM tasks
            WHERE projectid = @ProjectCode
            ORDER BY CAST(id AS UNSIGNED), id;
            """;

        var rows = await _db.QueryAsync<TaskModel>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<TaskModel?> GetTaskByIdAsync(
        string projectCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                id AS Id,
                projectid AS ProjectCode,
                name AS Name,
                priority AS Priority,
                status AS Status,
                COALESCE(baselineduration, 0) AS BaselineDuration,
                baselinestartdate AS BaselineStartDate,
                baselineenddate AS BaselineEndDate,
                startdate AS StartDate,
                enddate AS EndDate,
                COALESCE(progress, '0') AS Progress,
                CASE
                    WHEN parentid IS NULL OR TRIM(parentid) = '' OR TRIM(parentid) = '0'
                    THEN NULL
                ELSE TRIM(parentid)
                END AS Parentid,
                COALESCE(tasktype, 'Non-Fixed') AS TaskType,
                COALESCE(predecessor, '') AS Predecessor,
                COALESCE(baselinecost, 0) AS BaselineCost,
                COALESCE(notes, '') AS Notes
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<TaskModel?>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<TaskIDModel>> GetTaskOptionsForProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                id AS ID,
                name AS Name,
                parentid AS ParentID
            FROM tasks
            WHERE projectid = @ProjectCode
            ORDER BY CAST(id AS UNSIGNED), id;
            """;

        var rows = await _db.QueryAsync<TaskIDModel>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlySet<int>> GetAssignedTaskIdsAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT DISTINCT taskid
            FROM assignments
            WHERE projectcode = @ProjectCode
              AND taskid IS NOT NULL;
            """;

        var rows = await _db.QueryAsync<int>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows.ToHashSet();
    }

    public async Task<string> GetNextTaskIdAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COALESCE(MAX(CAST(id AS UNSIGNED)), 0) + 1
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id REGEXP '^[0-9]+$';
            """;

        var nextId = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return nextId <= 0 ? "1" : nextId.ToString();
    }

    public async Task<bool> TaskExistsAsync(
        string projectCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    public async Task CreateTaskAsync(
        string projectCode,
        string taskId,
        NewtaskModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        const string sql = """
            INSERT INTO tasks
            (
                id,
                name,
                parentid,
                baselineworkhrs,
                baselinecost,
                baselineduration,
                duration,
                predecessor,
                baselinestartdate,
                startdate,
                baselineenddate,
                enddate,
                priority,
                notes,
                status,
                projectid,
                progress,
                cost,
                work,
                tasktype
            )
            VALUES
            (
                @TaskId,
                @Name,
                @ParentID,
                @BaselineWorkHrs,
                @BaselineCost,
                @BaselineDuration,
                @BaselineDuration,
                @Predecessor,
                @BaselineStartDate,
                @BaselineStartDate,
                @BaselineEndDate,
                @BaselineEndDate,
                @Priority,
                @Notes,
                @Status,
                @ProjectCode,
                '0',
                '0.00',
                '0',
                @TaskType
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                TaskId = taskId,
                Name = task.Name.Trim(),
                ParentID = string.IsNullOrWhiteSpace(task.ParentID) ? null : task.ParentID.Trim(),
                task.BaselineWorkHrs,
                task.BaselineCost,
                task.BaselineDuration,
                Predecessor = string.IsNullOrWhiteSpace(task.predecessor) ? null : task.predecessor.Trim(),
                BaselineStartDate = task.BaselineStartDate?.ToString("yyyy-MM-dd"),
                BaselineEndDate = task.BaselineEndDate?.ToString("yyyy-MM-dd"),
                Priority = task.Priority.Trim(),
                Notes = task.Notes.Trim(),
                Status = task.Status.Trim(),
                ProjectCode = projectCode,
                TaskType = string.IsNullOrWhiteSpace(task.Tasktype) ? "Non-Fixed" : task.Tasktype.Trim()
            },
            cancellationToken: cancellationToken);
    }

    public async Task UpdateTaskAsync(
        string projectCode,
        TaskModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        const string sql = """
            UPDATE tasks
            SET
                name = @Name,
                parentid = @ParentId,
                baselinestartdate = @BaselineStartDate,
                baselineenddate = @BaselineEndDate,
                baselinecost = @BaselineCost,
                status = @Status,
                priority = @Priority,
                baselineduration = @BaselineDuration,
                predecessor = @Predecessor,
                notes = @Notes
            WHERE id = @Id
              AND projectid = @ProjectCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Name = task.Name.Trim(),
                ParentId = string.IsNullOrWhiteSpace(task.Parentid) ? null : task.Parentid.Trim(),
                BaselineStartDate = task.BaselineStartDate?.ToString("yyyy-MM-dd"),
                BaselineEndDate = task.BaselineEndDate?.ToString("yyyy-MM-dd"),
                task.BaselineCost,
                task.Status,
                task.Priority,
                task.BaselineDuration,
                Predecessor = string.IsNullOrWhiteSpace(task.Predecessor) ? null : task.Predecessor.Trim(),
                Notes = task.Notes ?? string.Empty,
                task.Id,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task<bool> HasChildrenAsync(
        string projectCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM tasks
            WHERE projectid = @ProjectCode
              AND parentid = @TaskId;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    public async Task<bool> HasAssignmentsAsync(
        string projectCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM assignments
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    public async Task<bool> DeleteTaskAsync(
        string projectCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            DELETE FROM tasks
            WHERE id = @TaskId
              AND projectid = @ProjectCode;
            """;

        var affectedRows = await _db.ExecuteAsync(
            sql,
            new
            {
                TaskId = taskId,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);

        return affectedRows > 0;
    }
}