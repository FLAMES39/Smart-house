using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Progresstracking.TaskStatus.Models;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;

using TaskAssignmentModel =
    SmartHouse.Pages.Progresstracking.TaskStatus.Models.AssignmentModel;

using TaskResourceInfoModel =
    SmartHouse.Pages.Progresstracking.TaskStatus.Models.ResourceInfoModel;

using TaskResourceAssignmentViewModel =
    SmartHouse.Pages.Progresstracking.TaskStatus.Models.ResourceAssignmentViewModel;
//public sealed class Taskstatusrepository
//{
//    private readonly IDapperExecutor _db;
//    private readonly IProjectContextService _projectContextService;

//    public Taskstatusrepository(
//        IDapperExecutor db,
//        IProjectContextService projectContextService)
//    {
//        _db = db ?? throw new ArgumentNullException(nameof(db));
//        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
//    }

//    public async Task<IEnumerable<SmartHouse.Pages.Progresstracking.TaskStatus.ResourceInfoModel>> GetAllResourcesAsync(
//        CancellationToken cancellationToken = default)
//    {
//        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

//        if (!projectContext.HasProject)
//            return Array.Empty<SmartHouse.Pages.Progresstracking.TaskStatus.ResourceInfoModel>();

//        var sql = """
//            SELECT
//                resourceid AS Id,
//                resourcename AS Name,
//                maxunits AS MaxUnit,
//                role AS `Group`,
//                progress AS Progress
//            FROM resources
//            """;

//        object parameters = new { };

//        if (!projectContext.IsAllProjects)
//        {
//            sql += " WHERE projectcode = @ProjectCode ";
//            parameters = new { ProjectCode = projectContext.ProjectId };
//        }

//        sql += " ORDER BY resourcename;";

//        return await _db.QueryAsync<SmartHouse.Pages.Progresstracking.TaskStatus.ResourceInfoModel>(
//            sql,
//            parameters,
//            cancellationToken: cancellationToken);
//    }

//    public Task<IEnumerable<SmartHouse.Pages.Progresstracking.TaskStatus.ResourceInfoModel>> GetAllResAsync(
//        CancellationToken cancellationToken = default)
//    {
//        return GetAllResourcesAsync(cancellationToken);
//    }

//    public async Task<IEnumerable<AssignmentModel>> GetAllAssignmentsAsync(
//        CancellationToken cancellationToken = default)
//    {
//        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

//        if (!projectContext.HasProject)
//            return Array.Empty<AssignmentModel>();

//        var sql = """
//            SELECT
//                id,
//                taskid,
//                resourceid,
//                unit
//            FROM assignments
//            """;

//        object parameters = new { };

//        if (!projectContext.IsAllProjects)
//        {
//            sql += " WHERE projectcode = @ProjectCode ";
//            parameters = new { ProjectCode = projectContext.ProjectId };
//        }

//        sql += " ORDER BY id;";

//        return await _db.QueryAsync<AssignmentModel>(
//            sql,
//            parameters,
//            cancellationToken: cancellationToken);
//    }

//    public Task<IEnumerable<AssignmentModel>> GetAllAssAsync(
//        CancellationToken cancellationToken = default)
//    {
//        return GetAllAssignmentsAsync(cancellationToken);
//    }

//    public async Task<IEnumerable<dynamic>> GetTaskCollectionDynamicAsync(
//        CancellationToken cancellationToken = default)
//    {
//        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

//        if (!projectContext.HasProject)
//            return Array.Empty<TaskInfModel>();

//        var sql = """
//            SELECT
//                id,
//                name,
//                startdate,
//                enddate,
//                baselinestartdate,
//                baselineenddate,
//                work,
//                duration,
//                progress,
//                parentid,
//                predecessor,
//                tasktype,
//                cost
//            FROM tasks
//            """;

//        object parameters = new { };

//        if (!projectContext.IsAllProjects)
//        {
//            sql += " WHERE projectid = @ProjectCode ";
//            parameters = new { ProjectCode = projectContext.ProjectId };
//        }

//        sql += " ORDER BY id;";

//        return await _db.QueryAsync<TaskInfModel>(
//            sql,
//            parameters,
//            cancellationToken: cancellationToken);
//    }

//    public Task<IEnumerable<dynamic>> GetTaskCollDynamicAsync(
//        CancellationToken cancellationToken = default)
//    {
//        return GetTaskCollectionDynamicAsync(cancellationToken);
//    }

//    public async Task<IEnumerable<TaskInfModel>> GetTaskByIdAsync(
//        int id,
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            SELECT *
//            FROM tasks
//            WHERE id = @Id
//              AND id != 0
//              AND projectid = @ProjectCode;
//            """;

//        return await _db.QueryAsync<TaskInfModel>(
//            sql,
//            new
//            {
//                Id = id,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task<IEnumerable<AssignmentModel>> GetResourcesByTaskIdAsync(
//        string taskId,
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            SELECT
//                taskid,
//                resourceid
//            FROM assignments
//            WHERE taskid = @TaskId
//              AND projectcode = @ProjectCode;
//            """;

//        return await _db.QueryAsync<AssignmentModel>(
//            sql,
//            new
//            {
//                TaskId = taskId,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task TaskAllocationAsync(
//        TaskInfModel task,
//        CancellationToken cancellationToken = default)
//    {
//        ArgumentNullException.ThrowIfNull(task);

//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            UPDATE tasks
//            SET
//                name = @Name,
//                startdate = @StartDate,
//                enddate = @EndDate,
//                duration = @Duration,
//                progress = @Progress,
//                work = @Work,
//                tasktype = @TaskType,
//                cost = @Cost,
//                predecessor = @Predecessor
//            WHERE id = @Id
//              AND projectid = @ProjectCode;
//            """;

//        await _db.ExecuteAsync(
//            sql,
//            new
//            {
//                task.Name,
//                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
//                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
//                Duration = task.Duration ?? (object)DBNull.Value,
//                task.Progress,
//                Work = task.Work ?? (object)DBNull.Value,
//                task.TaskType,
//                task.Cost,
//                Predecessor = string.IsNullOrWhiteSpace(task.Predecessor) ? null : task.Predecessor.Trim(),
//                task.Id,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task<bool> DeleteAssignmentAsync(
//        int? taskId,
//        CancellationToken cancellationToken = default)
//    {
//        if (taskId is null)
//            return false;

//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            DELETE FROM assignments
//            WHERE projectcode = @ProjectCode
//              AND taskid = @TaskId;
//            """;

//        var affectedRows = await _db.ExecuteAsync(
//            sql,
//            new
//            {
//                TaskId = taskId,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);

//        return affectedRows > 0;
//    }

//    public async Task SaveAssignamentsAsync(
//        List<SmartHouse.Pages.Progresstracking.TaskStatus.ResourceAssignmentViewModel> addassignments,
//        int? Selectedtaskid,
//        CancellationToken cancellationToken = default)
//    {
//        if (addassignments is null || addassignments.Count == 0 || Selectedtaskid is null)
//            return;

//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        var maxAssignmentId = await _db.ExecuteScalarAsync<int?>(
//            "SELECT MAX(CAST(id AS UNSIGNED)) FROM assignments;",
//            new { },
//            cancellationToken: cancellationToken) ?? 0;

//        var assignmentData = addassignments.Select((assignment, index) => new
//        {
//            ProjectCode = projectCode,
//            ID = (maxAssignmentId + index + 1).ToString(),
//            TaskID = Selectedtaskid,
//            ResourceID = assignment.ResourceId,
//            Unit = assignment.Unit
//        });

//        const string sql = """
//            INSERT INTO assignments
//            (
//                projectcode,
//                id,
//                taskid,
//                resourceid,
//                unit
//            )
//            VALUES
//            (
//                @ProjectCode,
//                @ID,
//                @TaskID,
//                @ResourceID,
//                @Unit
//            );
//            """;

//        await _db.ExecuteAsync(
//            sql,
//            assignmentData,
//            cancellationToken: cancellationToken);
//    }

//    public async Task<List<TaskInfModel>> GetChildTasksFromDatabaseAsync(
//        string parentTaskId,
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            SELECT *
//            FROM tasks
//            WHERE parentid = @ParentId
//              AND projectid = @ProjectCode;
//            """;

//        var rows = await _db.QueryAsync<TaskInfModel>(
//            sql,
//            new
//            {
//                ParentId = parentTaskId,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);

//        return rows.ToList();
//    }

//    public async Task<string?> GetParentId(
//        string Id,
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            SELECT parentid
//            FROM tasks
//            WHERE id = @Id
//              AND projectid = @ProjectCode
//            LIMIT 1;
//            """;

//        return await _db.ExecuteScalarAsync<string?>(
//            sql,
//            new
//            {
//                Id,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task UpdateTaskInDatabaseAsync(
//        TaskInfModel task,
//        CancellationToken cancellationToken = default)
//    {
//        ArgumentNullException.ThrowIfNull(task);

//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            UPDATE tasks
//            SET
//                work = @Work,
//                progress = @Progress,
//                startdate = @StartDate,
//                enddate = @EndDate,
//                duration = @Duration
//            WHERE id = @Id
//              AND projectid = @ProjectCode;
//            """;

//        await _db.ExecuteAsync(
//            sql,
//            new
//            {
//                Work = task.Work ?? (object)DBNull.Value,
//                task.Progress,
//                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
//                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
//                Duration = task.Duration ?? (object)DBNull.Value,
//                task.Id,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task<string?> GetProjectProgress(
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            SELECT
//                ROUND(
//                    COALESCE(SUM(progress * duration) / NULLIF(SUM(duration), 0), 0),
//                    2
//                ) AS Progress
//            FROM tasks
//            WHERE projectid = @ProjectCode
//              AND (parentid IS NULL OR parentid = '');
//            """;

//        return await _db.ExecuteScalarAsync<string?>(
//            sql,
//            new { ProjectCode = projectCode },
//            cancellationToken: cancellationToken);
//    }

//    public async Task UpdateProjectProgressAsync(
//        string? projectprogress,
//        CancellationToken cancellationToken = default)
//    {
//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            UPDATE projects
//            SET progress = @Progress
//            WHERE projectid = @ProjectCode;
//            """;

//        await _db.ExecuteAsync(
//            sql,
//            new
//            {
//                Progress = projectprogress,
//                ProjectCode = projectCode
//            },
//            cancellationToken: cancellationToken);
//    }

//    public async Task InsertTaskProgressTimestampAsync(
//        TaskInfModel task,
//        string? projectprogress,
//        CancellationToken cancellationToken = default)
//    {
//        ArgumentNullException.ThrowIfNull(task);

//        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

//        const string sql = """
//            INSERT INTO taskprogresstimestamp
//            (
//                projectid,
//                taskid,
//                parentid,
//                progress,
//                projectprogress,
//                status,
//                work,
//                startdate,
//                enddate,
//                duration,
//                timestamp
//            )
//            VALUES
//            (
//                @ProjectId,
//                @TaskId,
//                @ParentId,
//                @Progress,
//                @ProjectProgress,
//                @Status,
//                @Work,
//                @StartDate,
//                @EndDate,
//                @Duration,
//                @Timestamp
//            );
//            """;

//        await _db.ExecuteAsync(
//            sql,
//            new
//            {
//                ProjectId = projectCode,
//                TaskId = task.Id.ToString(),
//                ParentId = task.ParentId ?? (object)DBNull.Value,
//                task.Progress,
//                ProjectProgress = projectprogress,
//                Status = task.TaskType ?? "Updated",
//                Work = task.Work?.ToString(),
//                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
//                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
//                Duration = task.Duration?.ToString(),
//                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
//            },
//            cancellationToken: cancellationToken);
//    }

//    private async Task<string> GetRequiredSpecificProjectCodeAsync(
//        CancellationToken cancellationToken)
//    {
//        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

//        if (!projectContext.HasProject || projectContext.IsAllProjects)
//            throw new InvalidOperationException("Please select a specific project before performing this action.");

//        return projectContext.ProjectId;
//    }
//}


public sealed class Taskstatusrepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;

    public Taskstatusrepository(
        IDapperExecutor db,
        IProjectContextService projectContextService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
    }

    public async Task<IReadOnlyList<TaskResourceInfoModel>> GetResourcesAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService
            .GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TaskResourceInfoModel>();

        var sql = """
            SELECT
                resourceid AS Id,
                COALESCE(resourcename, CONCAT('Resource ', resourceid)) AS Name,
                CAST(COALESCE(maxunits, 0) AS DECIMAL(18,2)) AS MaxUnit,
                COALESCE(role, '') AS `Group`,
                CAST(COALESCE(progress, 0) AS DECIMAL(18,2)) AS Progress,
                CAST(0 AS DECIMAL(18,2)) AS Duration
            FROM resources
            """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += "\nWHERE projectcode = @ProjectCode\n";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += "\nORDER BY resourcename, resourceid;";

        var rows = await _db.QueryAsync<TaskResourceInfoModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<TaskAssignmentModel>> GetAssignmentsAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService
            .GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TaskAssignmentModel>();

        var sql = """
            SELECT
                CAST(COALESCE(projectcode, 0) AS SIGNED) AS ProjectCode,
                CAST(COALESCE(id, 0) AS SIGNED) AS Id,
                CAST(COALESCE(taskid, 0) AS SIGNED) AS TaskId,
                CAST(COALESCE(resourceid, 0) AS SIGNED) AS ResourceId,
                CAST(COALESCE(unit, 0) AS DECIMAL(18,2)) AS Unit,
                COALESCE(isactive, 1) AS IsSelected
            FROM assignments
            WHERE COALESCE(isactive, 1) = 1
            """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += "\nAND projectcode = @ProjectCode\n";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += "\nORDER BY CAST(id AS UNSIGNED), taskid, resourceid;";

        var rows = await _db.QueryAsync<TaskAssignmentModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<TaskInfModel>> GetTasksAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService
            .GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TaskInfModel>();

        var sql = """
            SELECT
                CAST(NULLIF(projectid, '') AS SIGNED) AS ProjectCode,
                CAST(NULLIF(id, '') AS SIGNED) AS Id,
                COALESCE(name, '') AS Name,
                startdate AS StartDate,
                enddate AS EndDate,
                baselinestartdate AS BaselineStartDate,
                baselineenddate AS BaselineEndDate,
                CAST(COALESCE(work, 0) AS DECIMAL(18,2)) AS Work,
                CAST(COALESCE(duration, 0) AS DECIMAL(18,2)) AS Duration,
                CAST(COALESCE(progress, 0) AS DECIMAL(18,2)) AS Progress,
                CAST(COALESCE(additionalcost, 0) AS DECIMAL(18,2)) AS AdditionalCost,
                CAST(COALESCE(cost, 0) AS DECIMAL(18,2)) AS Cost,
                NULLIF(parentid, '') AS ParentId,
                NULLIF(predecessor, '') AS Predecessor,
                COALESCE(notes, '') AS Notes,
                NULLIF(tasktype, '') AS TaskType,
                COALESCE(status, '') AS Status,
                COALESCE(priority, '') AS Priority
            FROM tasks
            """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += "\nWHERE projectid = @ProjectCode\n";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += "\nORDER BY CAST(id AS UNSIGNED), id;";

        var rows = await _db.QueryAsync<TaskInfModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<TaskInfModel?> GetTaskAsync(
        int taskId,
        CancellationToken cancellationToken = default)
    {
        if (taskId <= 0)
            return null;

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            SELECT
                CAST(NULLIF(projectid, '') AS SIGNED) AS ProjectCode,
                CAST(NULLIF(id, '') AS SIGNED) AS Id,
                COALESCE(name, '') AS Name,
                startdate AS StartDate,
                enddate AS EndDate,
                baselinestartdate AS BaselineStartDate,
                baselineenddate AS BaselineEndDate,
                CAST(COALESCE(work, 0) AS DECIMAL(18,2)) AS Work,
                CAST(COALESCE(duration, 0) AS DECIMAL(18,2)) AS Duration,
                CAST(COALESCE(progress, 0) AS DECIMAL(18,2)) AS Progress,
                CAST(COALESCE(additionalcost, 0) AS DECIMAL(18,2)) AS AdditionalCost,
                CAST(COALESCE(cost, 0) AS DECIMAL(18,2)) AS Cost,
                NULLIF(parentid, '') AS ParentId,
                NULLIF(predecessor, '') AS Predecessor,
                COALESCE(notes, '') AS Notes,
                NULLIF(tasktype, '') AS TaskType,
                COALESCE(status, '') AS Status,
                COALESCE(priority, '') AS Priority
            FROM tasks
            WHERE id = @TaskId
              AND projectid = @ProjectCode
            LIMIT 1;
            """;

        var rows = await _db.QueryAsync<TaskInfModel>(
            sql,
            new
            {
                TaskId = taskId,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault();
    }

    public async Task<IReadOnlyList<TaskProgressHistoryModel>> GetTaskProgressHistoryAsync(
        int taskId,
        CancellationToken cancellationToken = default)
    {
        if (taskId <= 0)
            return Array.Empty<TaskProgressHistoryModel>();

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                CAST(NULLIF(projectid, '') AS SIGNED) AS ProjectId,
                CAST(NULLIF(taskid, '') AS SIGNED) AS TaskId,
                NULLIF(parentid, '') AS ParentId,
                CAST(COALESCE(progress, 0) AS DECIMAL(18,2)) AS Progress,
                CAST(COALESCE(projectprogress, 0) AS DECIMAL(18,2)) AS ProjectProgress,
                COALESCE(status, '') AS Status,
                CAST(COALESCE(work, 0) AS DECIMAL(18,2)) AS Work,
                startdate AS StartDate,
                enddate AS EndDate,
                CAST(COALESCE(duration, 0) AS DECIMAL(18,2)) AS Duration,
                timestamp AS Timestamp
            FROM taskprogresstimestamp
            WHERE projectid = @ProjectCode
              AND taskid = @TaskId
            ORDER BY timestamp DESC, autonumber DESC;
            """;

        var rows = await _db.QueryAsync<TaskProgressHistoryModel>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task UpdateTaskProgressAsync(
        TaskInfModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (!task.Id.HasValue || task.Id.Value <= 0)
            throw new InvalidOperationException("A valid task ID is required.");

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
        var normalizedStatus = ResolveStatusFromProgress(task.Progress, task.Status);

        const string sql = """
            UPDATE tasks
            SET
                progress = @Progress,
                work = @Work,
                notes = @Notes,
                status = @Status
            WHERE id = @TaskId
              AND projectid = @ProjectCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                task.Progress,
                Work = task.Work ?? 0,
                Notes = string.IsNullOrWhiteSpace(task.Notes) ? null : task.Notes.Trim(),
                Status = normalizedStatus,
                TaskId = task.Id.Value,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);

        task.Status = normalizedStatus;
    }

    public async Task UpdateTaskExecutionStatusAsync(
        int taskId,
        string status,
        CancellationToken cancellationToken = default)
    {
        if (taskId <= 0)
            throw new ArgumentOutOfRangeException(nameof(taskId));

        if (string.IsNullOrWhiteSpace(status))
            throw new ArgumentException("Task status is required.", nameof(status));

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            UPDATE tasks
            SET status = @Status
            WHERE id = @TaskId
              AND projectid = @ProjectCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                TaskId = taskId,
                Status = status.Trim(),
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task UpdateTaskRollupAsync(
        TaskInfModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        if (!task.Id.HasValue || task.Id.Value <= 0)
            throw new InvalidOperationException("A valid task ID is required.");

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
        var status = ResolveStatusFromProgress(task.Progress, task.Status);

        const string sql = """
            UPDATE tasks
            SET
                work = @Work,
                progress = @Progress,
                startdate = @StartDate,
                enddate = @EndDate,
                duration = @Duration,
                status = @Status
            WHERE id = @TaskId
              AND projectid = @ProjectCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Work = task.Work ?? 0,
                task.Progress,
                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                Duration = task.Duration ?? 0,
                Status = status,
                TaskId = task.Id.Value,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<TaskInfModel>> GetChildTasksAsync(
        string parentTaskId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(parentTaskId))
            return Array.Empty<TaskInfModel>();

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            SELECT
                CAST(NULLIF(projectid, '') AS SIGNED) AS ProjectCode,
                CAST(NULLIF(id, '') AS SIGNED) AS Id,
                COALESCE(name, '') AS Name,
                startdate AS StartDate,
                enddate AS EndDate,
                CAST(COALESCE(work, 0) AS DECIMAL(18,2)) AS Work,
                CAST(COALESCE(duration, 0) AS DECIMAL(18,2)) AS Duration,
                CAST(COALESCE(progress, 0) AS DECIMAL(18,2)) AS Progress,
                NULLIF(parentid, '') AS ParentId,
                NULLIF(predecessor, '') AS Predecessor,
                COALESCE(status, '') AS Status,
                COALESCE(tasktype, '') AS TaskType
            FROM tasks
            WHERE parentid = @ParentTaskId
              AND projectid = @ProjectCode
            ORDER BY CAST(id AS UNSIGNED), id;
            """;

        var rows = await _db.QueryAsync<TaskInfModel>(
            sql,
            new
            {
                ParentTaskId = parentTaskId.Trim(),
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<string?> GetParentIdAsync(
        string taskId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(taskId))
            return null;

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            SELECT NULLIF(parentid, '')
            FROM tasks
            WHERE id = @TaskId
              AND projectid = @ProjectCode
            LIMIT 1;
            """;

        return await _db.ExecuteScalarAsync<string?>(
            sql,
            new
            {
                TaskId = taskId.Trim(),
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task<double> GetProjectProgressAsync(
        CancellationToken cancellationToken = default)
    {
        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            SELECT
                ROUND(
                    COALESCE(
                        SUM(CAST(COALESCE(progress, 0) AS DECIMAL(18,4)) *
                            CAST(COALESCE(duration, 0) AS DECIMAL(18,4))) /
                        NULLIF(SUM(CAST(COALESCE(duration, 0) AS DECIMAL(18,4))), 0),
                        0
                    ),
                    2
                )
            FROM tasks
            WHERE projectid = @ProjectCode
              AND (parentid IS NULL OR TRIM(parentid) = '');
            """;

        var value = await _db.ExecuteScalarAsync<decimal?>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return Convert.ToDouble(value ?? 0m);
    }

    public async Task UpdateProjectProgressAsync(
        double projectProgress,
        CancellationToken cancellationToken = default)
    {
        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            UPDATE projects
            SET progress = @Progress
            WHERE projectid = @ProjectCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Progress = Math.Clamp(projectProgress, 0, 100),
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task InsertTaskProgressTimestampAsync(
        TaskInfModel task,
        double projectProgress,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            INSERT INTO taskprogresstimestamp
            (
                projectid,
                taskid,
                parentid,
                progress,
                projectprogress,
                status,
                work,
                startdate,
                enddate,
                duration,
                timestamp
            )
            VALUES
            (
                @ProjectId,
                @TaskId,
                @ParentId,
                @Progress,
                @ProjectProgress,
                @Status,
                @Work,
                @StartDate,
                @EndDate,
                @Duration,
                @Timestamp
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = projectCode,
                TaskId = task.Id?.ToString(),
                ParentId = string.IsNullOrWhiteSpace(task.ParentId) ? null : task.ParentId.Trim(),
                Progress = Math.Clamp(task.Progress, 0, 100),
                ProjectProgress = Math.Clamp(projectProgress, 0, 100),
                Status = ResolveStatusFromProgress(task.Progress, task.Status),
                Work = task.Work ?? 0,
                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                Duration = task.Duration ?? 0,
                Timestamp = DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss")
            },
            cancellationToken: cancellationToken);
    }

    /* Compatibility methods retained so existing modules continue to compile. */

    public async Task<IEnumerable<TaskResourceInfoModel>> GetAllResourcesAsync(
        CancellationToken cancellationToken = default) =>
        await GetResourcesAsync(cancellationToken);

    public Task<IEnumerable<TaskResourceInfoModel>> GetAllResAsync(
        CancellationToken cancellationToken = default) =>
        GetAllResourcesAsync(cancellationToken);

    public async Task<IEnumerable<TaskAssignmentModel>> GetAllAssignmentsAsync(
        CancellationToken cancellationToken = default) =>
        await GetAssignmentsAsync(cancellationToken);

    public Task<IEnumerable<TaskAssignmentModel>> GetAllAssAsync(
        CancellationToken cancellationToken = default) =>
        GetAllAssignmentsAsync(cancellationToken);

    public async Task<IEnumerable<dynamic>> GetTaskCollectionDynamicAsync(
        CancellationToken cancellationToken = default)
    {
        var rows = await GetTasksAsync(cancellationToken);
        return rows.Cast<dynamic>();
    }

    public Task<IEnumerable<dynamic>> GetTaskCollDynamicAsync(
        CancellationToken cancellationToken = default) =>
        GetTaskCollectionDynamicAsync(cancellationToken);

    public async Task<IEnumerable<TaskInfModel>> GetTaskByIdAsync(
        int id,
        CancellationToken cancellationToken = default)
    {
        var task = await GetTaskAsync(id, cancellationToken);
        return task is null ? Array.Empty<TaskInfModel>() : new[] { task };
    }

    public async Task<IEnumerable<TaskAssignmentModel>> GetResourcesByTaskIdAsync(
        string taskId,
        CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(taskId, out var parsedTaskId))
            return Array.Empty<TaskAssignmentModel>();

        var assignments = await GetAssignmentsAsync(cancellationToken);
        return assignments.Where(x => x.TaskId == parsedTaskId).ToList();
    }

    public async Task TaskAllocationAsync(
        TaskInfModel task,
        CancellationToken cancellationToken = default) =>
        await UpdateTaskProgressAsync(task, cancellationToken);

    public async Task<List<TaskInfModel>> GetChildTasksFromDatabaseAsync(
        string parentTaskId,
        CancellationToken cancellationToken = default) =>
        (await GetChildTasksAsync(parentTaskId, cancellationToken)).ToList();

    public Task<string?> GetParentId(
        string id,
        CancellationToken cancellationToken = default) =>
        GetParentIdAsync(id, cancellationToken);

    public Task UpdateTaskInDatabaseAsync(
        TaskInfModel task,
        CancellationToken cancellationToken = default) =>
        UpdateTaskRollupAsync(task, cancellationToken);

    public async Task<string?> GetProjectProgress(
        CancellationToken cancellationToken = default) =>
        (await GetProjectProgressAsync(cancellationToken)).ToString("0.##");

    public async Task UpdateProjectProgressAsync(
        string? projectProgress,
        CancellationToken cancellationToken = default)
    {
        _ = double.TryParse(projectProgress, out var parsed);
        await UpdateProjectProgressAsync(parsed, cancellationToken);
    }

    public async Task InsertTaskProgressTimestampAsync(
        TaskInfModel task,
        string? projectProgress,
        CancellationToken cancellationToken = default)
    {
        _ = double.TryParse(projectProgress, out var parsed);
        await InsertTaskProgressTimestampAsync(task, parsed, cancellationToken);
    }

    public async Task<bool> DeleteAssignmentAsync(
        int? taskId,
        CancellationToken cancellationToken = default)
    {
        if (!taskId.HasValue)
            return false;

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

        const string sql = """
            DELETE FROM assignments
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId;
            """;

        var affected = await _db.ExecuteAsync(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId.Value
            },
            cancellationToken: cancellationToken);

        return affected > 0;
    }

    public async Task SaveAssignamentsAsync(List<TaskResourceAssignmentViewModel> assignments,int? selectedTaskId,CancellationToken cancellationToken = default)
    {
        if (assignments is null || assignments.Count == 0 || !selectedTaskId.HasValue)
            return;

        var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
        var maxAssignmentId = await _db.ExecuteScalarAsync<int?>(
            "SELECT MAX(CAST(id AS UNSIGNED)) FROM assignments;",
            new { },
            cancellationToken: cancellationToken) ?? 0;

        var rows = assignments.Select((assignment, index) => new
        {
            ProjectCode = projectCode,
            Id = (maxAssignmentId + index + 1).ToString(),
            TaskId = selectedTaskId.Value,
            ResourceId = assignment.ResourceId,
            Unit = assignment.Unit
        });

        const string sql = """
            INSERT INTO assignments
            (
                projectcode,
                id,
                taskid,
                resourceid,
                unit
            )
            VALUES
            (
                @ProjectCode,
                @Id,
                @TaskId,
                @ResourceId,
                @Unit
            );
            """;

        await _db.ExecuteAsync(
            sql,
            rows,
            cancellationToken: cancellationToken);
    }

    private async Task<string> GetRequiredSpecificProjectCodeAsync(
        CancellationToken cancellationToken)
    {
        var projectContext = await _projectContextService
            .GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
        {
            throw new InvalidOperationException(
                "Please select a specific project before performing this action.");
        }

        return projectContext.ProjectId;
    }

    private static string ResolveStatusFromProgress(double progress, string? currentStatus)
    {
        if (progress >= 100)
            return "Completed";

        if (progress > 0)
            return "In Progress";

        return string.Equals(currentStatus, "In Progress", StringComparison.OrdinalIgnoreCase)
            ? "In Progress"
            : "Not Started";
    }
}
