using Dapper;
using Dynamic;
using Google.Protobuf.WellKnownTypes;
using MySqlConnector;
using MySqlX.XDevAPI.Common;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Progresstracking.Milestones;
using SmartHouse.Pages.Projectinitialization.Projects;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;
using SmartHouse.Pages.Projectinitialization.Resources;
using SmartHouse.Pages.Projectinitialization.Tasks;
using SmartHouse.Pages.PublicClass;
using Syncfusion.Blazor.Data;
using Syncfusion.ExcelExport;
using System.Collections.Generic;
using System.Data;
using System.Threading.Tasks;
using static SmartHouse.Pages.Projectinitialization.ResourceAllocation.Resourceallocation;


public sealed class Resourceallocationrepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;

    public Resourceallocationrepository(
        IDapperExecutor db,
        IProjectContextService projectContextService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
    }

    public async Task<IEnumerable<ResourceInfoModel>> GetAllResourcesAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<ResourceInfoModel>();

        var sql = """
            SELECT
                resourceid AS Id,
                resourcename AS Name,
                maxunits AS MaxUnit,
                role AS `Group`,
                progress AS Progress
            FROM resources
            """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += " WHERE projectcode = @ProjectCode ";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += " ORDER BY resourcename;";

        return await _db.QueryAsync<ResourceInfoModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    public Task<IEnumerable<ResourceInfoModel>> GetAllResAsync(
        CancellationToken cancellationToken = default)
    {
        return GetAllResourcesAsync(cancellationToken);
    }

    public async Task<IEnumerable<AssignmentModel>> GetAllAssignmentsAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<AssignmentModel>();

        var sql = """
            SELECT
                id,
                taskid,
                resourceid,
                unit
            FROM assignments
            """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += " WHERE projectcode = @ProjectCode ";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += " ORDER BY id;";

        return await _db.QueryAsync<AssignmentModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    public Task<IEnumerable<AssignmentModel>> GetAllAssAsync(
        CancellationToken cancellationToken = default)
    {
        return GetAllAssignmentsAsync(cancellationToken);
    }

    public async Task<IEnumerable<TaskInfoModel>> GetTaskCollectionDynamicAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TaskInfoModel>();

        var sql = """
        SELECT
            projectid AS ProjectCode,
            id AS Id,
            name AS Name,status AS Status,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            parentid AS ParentId,
            predecessor AS Predecessor,
            tasktype AS TaskType,
            cost AS Cost,
            additionalcost AS AdditionalCost
        FROM tasks
        """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += " WHERE projectid = @ProjectCode ";
            parameters = new { ProjectCode = projectContext.ProjectId };
        }

        sql += " ORDER BY projectid, id;";

        return await _db.QueryAsync<TaskInfoModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }

    public Task<IEnumerable<TaskInfoModel>> GetTaskCollDynamicAsync(
        CancellationToken cancellationToken = default)
    {
        return GetTaskCollectionDynamicAsync(cancellationToken);
    }

    //public async Task<IEnumerable<TaskInfoModel>> GetTaskByIdAsync(
    //    int? id,
    //    CancellationToken cancellationToken = default)
    //{
    //    var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

    //    const string sql = """
    //        SELECT *
    //        FROM tasks
    //        WHERE id = @Id
    //          AND id != 0
    //          AND projectid = @ProjectCode;
    //        """;

    //    return await _db.QueryAsync<TaskInfoModel>(
    //        sql,
    //        new
    //        {
    //            Id = id,
    //            ProjectCode = projectCode
    //        },
    //        cancellationToken: cancellationToken);
    //}
    public async Task<TaskInfoModel?> GetTaskByIdAsync(int? id,int? taskProjectCode = null,CancellationToken cancellationToken = default)
    {
        if (!id.HasValue || id.Value <= 0)
            return null;

        var projectCode = await ResolveActionProjectCodeAsync(
            taskProjectCode,
            cancellationToken);

        const string sql = """
        SELECT
            projectid AS ProjectCode,
            id AS Id,
            name AS Name,status AS Status,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            additionalcost AS AdditionalCost,
            cost AS Cost,
            parentid AS ParentId,
            predecessor AS Predecessor,
            notes AS Notes,
            tasktype AS TaskType,
            baselinestartdate AS BaselineStartDate,
            baselineenddate AS BaselineEndDate
              FROM tasks
        WHERE id = @Id
          AND projectid = @ProjectCode
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<TaskInfoModel>(
            sql,
            new
            {
                Id = id.Value,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }
    private async Task<string> ResolveActionProjectCodeAsync(int? taskProjectCode,CancellationToken cancellationToken)
    {
        if (taskProjectCode.HasValue && taskProjectCode.Value > 0)
            return taskProjectCode.Value.ToString();

        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (projectContext.HasProject && !projectContext.IsAllProjects)
            return projectContext.ProjectId;

        throw new InvalidOperationException(
            "This task is not linked to a project. Please select a specific project before performing this action.");
    }
    public Task<TaskInfoModel?> GetSingleTaskByIdAsync(
        int id,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        return GetTaskByIdAsync(id, taskProjectCode, cancellationToken);
    }

    public async Task<IEnumerable<AssignmentModel>> GetResourcesByTaskIdAsync(
        string taskId,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(
            taskProjectCode,
            cancellationToken);

        const string sql = """
        SELECT
            projectcode AS ProjectCode,
            id AS Id,
            taskid AS TaskId,
            resourceid AS ResourceId,
            unit AS Unit,
            COALESCE(isactive, 1) AS IsActive,
            COALESCE(allocationstatus, 'Active') AS AllocationStatus,
            allocationrequestno AS AllocationRequestNo,
            deactivatedatutc AS DeactivatedAtUtc,
            deactivatedbyuserid AS DeactivatedByUserId,
            deactivationreason AS DeactivationReason,
            reassignedfromresourceid AS ReassignedFromResourceId,
            reassignedtoresourceid AS ReassignedToResourceId,
            closedatutc AS ClosedAtUtc,
            closedbyuserid AS ClosedByUserId,
            closurereason AS ClosureReason
        FROM assignments
        WHERE taskid = @TaskId
          AND projectcode = @ProjectCode
          AND COALESCE(isactive, 1) = 1;
        """;

        return await _db.QueryAsync<AssignmentModel>(
            sql,
            new
            {
                TaskId = taskId,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task TaskAllocationAsync(
        TaskInfoModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        var projectCode = await ResolveActionProjectCodeAsync(
            task.ProjectCode,
            cancellationToken);

        const string sql = """
        UPDATE tasks
        SET
            name = @Name,
            startdate = @StartDate,
            enddate = @EndDate,
            duration = @Duration,
            progress = @Progress,
            work = @Work,
            tasktype = @TaskType,
            cost = @Cost,
            additionalcost = @AdditionalCost,
            predecessor = @Predecessor
        WHERE id = @Id
          AND projectid = @ProjectCode;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                task.Name,
                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                Duration = task.Duration ?? (object)DBNull.Value,
                task.Progress,
                Work = task.Work ?? (object)DBNull.Value,
                task.TaskType,
                task.Cost,
                AdditionalCost = task.AdditionalCost ?? 0,
                Predecessor = string.IsNullOrWhiteSpace(task.Predecessor)
                    ? null
                    : task.Predecessor.Trim(),
                task.Id,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task<bool> DeleteAssignmentAsync(
        int? taskId,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        if (taskId is null)
            return false;

        var projectCode = await ResolveActionProjectCodeAsync(
            taskProjectCode,
            cancellationToken);

        const string sql = """
        DELETE FROM assignments
        WHERE projectcode = @ProjectCode
          AND taskid = @TaskId;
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

    //public async Task SaveAssignamentsAsync(
    //    List<ResourceAssignmentViewModel> addassignments,
    //    int? Selectedtaskid,
    //    CancellationToken cancellationToken = default)
    //{
    //    if (addassignments is null || addassignments.Count == 0 || Selectedtaskid is null)
    //        return;

    //    var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

    //    var maxAssignmentId = await _db.ExecuteScalarAsync<int?>(
    //        "SELECT MAX(CAST(id AS UNSIGNED)) FROM assignments;",
    //        new { },
    //        cancellationToken: cancellationToken) ?? 0;

    //    var assignmentData = addassignments.Select((assignment, index) => new
    //    {
    //        ProjectCode = projectCode,
    //        ID = (maxAssignmentId + index + 1).ToString(),
    //        TaskID = Selectedtaskid,
    //        ResourceID = assignment.ResourceId,
    //        Unit = assignment.Unit
    //    });

    //    const string sql = """
    //        INSERT INTO assignments
    //        (
    //            projectcode,
    //            id,
    //            taskid,
    //            resourceid,
    //            unit
    //        )
    //        VALUES
    //        (
    //            @ProjectCode,
    //            @ID,
    //            @TaskID,
    //            @ResourceID,
    //            @Unit
    //        );
    //        """;

    //    await _db.ExecuteAsync(
    //        sql,
    //        assignmentData,
    //        cancellationToken: cancellationToken);
    //}
    public async Task SaveAssignamentsAsync(List<ResourceAssignmentViewModel> addassignments,int? selectedTaskId,int? taskProjectCode = null,CancellationToken cancellationToken = default)
    {
        if (addassignments is null || addassignments.Count == 0 || selectedTaskId is null)
            return;

        var projectCode = await ResolveActionProjectCodeAsync(
            taskProjectCode,
            cancellationToken);

        var maxAssignmentId = await _db.ExecuteScalarAsync<int?>(
            "SELECT MAX(CAST(id AS UNSIGNED)) FROM assignments;",
            new { },
            cancellationToken: cancellationToken) ?? 0;

        var assignmentData = addassignments.Select((assignment, index) => new
        {
            ProjectCode = projectCode,
            ID = (maxAssignmentId + index + 1).ToString(),
            TaskID = selectedTaskId,
            ResourceID = assignment.ResourceId,
            Unit = assignment.Unit
        });

        const string sql = """
            INSERT INTO assignments
            (
                projectcode,
                id,
                taskid,
                resourceid,
                unit,
                isactive,
                allocationstatus
            )
            VALUES
            (
                @ProjectCode,
                @ID,
                @TaskID,
                @ResourceID,
                @Unit,
                1,
                'Active'
            );
            """;

        await _db.ExecuteAsync(
            sql,
            assignmentData,
            cancellationToken: cancellationToken);
    }
    public async Task<List<TaskInfoModel>> GetChildTasksFromDatabaseAsync(string parentTaskId,int? taskProjectCode = null,CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT
            projectid AS ProjectCode,
            id AS Id,
            name AS Name,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            parentid AS ParentId,
            predecessor AS Predecessor,
            tasktype AS TaskType,
            cost AS Cost,
            additionalcost AS AdditionalCost
        FROM tasks
        WHERE parentid = @ParentId
          AND projectid = @ProjectCode;
        """;

        var rows = await _db.QueryAsync<TaskInfoModel>(
            sql,
            new { ParentId = parentTaskId, ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<string?> GetParentId(string id,int? taskProjectCode = null,CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT parentid
        FROM tasks
        WHERE id = @Id
          AND projectid = @ProjectCode
        LIMIT 1;
        """;

        return await _db.ExecuteScalarAsync<string?>(
            sql,
            new { Id = id, ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }
    public async Task UpdateTaskInDatabaseAsync(
        TaskInfoModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        var projectCode = await ResolveActionProjectCodeAsync(task.ProjectCode, cancellationToken);

        const string sql = """
        UPDATE tasks
        SET
            work = @Work,
            progress = @Progress,
            startdate = @StartDate,
            enddate = @EndDate,
            duration = @Duration
        WHERE id = @Id
          AND projectid = @ProjectCode;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Work = task.Work ?? (object)DBNull.Value,
                task.Progress,
                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                Duration = task.Duration ?? (object)DBNull.Value,
                task.Id,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }


    public async Task UpdateTaskDatesAsync(
        TaskInfoModel task,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(task);

        var projectCode = await ResolveActionProjectCodeAsync(task.ProjectCode, cancellationToken);

        const string sql = """
        UPDATE tasks
        SET
            startdate = @StartDate,
            enddate = @EndDate,
            duration = @Duration
        WHERE id = @Id
          AND projectid = @ProjectCode;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                StartDate = task.StartDate?.ToString("yyyy-MM-dd"),
                EndDate = task.EndDate?.ToString("yyyy-MM-dd"),
                task.Duration,
                task.Id,
                ProjectCode = projectCode
            },
            cancellationToken: cancellationToken);
    }
    public async Task<TaskInfoModel?> GetParentTaskAsync(
        int? taskId,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT
            parentTask.projectid AS ProjectCode,
            parentTask.id AS Id,
            parentTask.name AS Name,
            parentTask.startdate AS StartDate,
            parentTask.enddate AS EndDate,
            parentTask.work AS Work,
            parentTask.duration AS Duration,
            parentTask.progress AS Progress,
            parentTask.parentid AS ParentId,
            parentTask.predecessor AS Predecessor,
            parentTask.tasktype AS TaskType,
            parentTask.cost AS Cost,
            parentTask.additionalcost AS AdditionalCost
        FROM tasks parentTask
        INNER JOIN tasks childTask
            ON childTask.parentid = parentTask.id
           AND childTask.projectid = parentTask.projectid
        WHERE childTask.id = @TaskId
          AND childTask.projectid = @ProjectCode
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<TaskInfoModel>(
            sql,
            new { TaskId = taskId, ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<TaskInfoModel>> GetChildTasksAsync(
        int? parentId,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT
            projectid AS ProjectCode,
            id AS Id,
            name AS Name,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            parentid AS ParentId,
            predecessor AS Predecessor,
            tasktype AS TaskType,
            cost AS Cost,
            additionalcost AS AdditionalCost
        FROM tasks
        WHERE parentid = @ParentId
          AND projectid = @ProjectCode;
        """;

        return await _db.QueryAsync<TaskInfoModel>(
            sql,
            new { ParentId = parentId, ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }


    public async Task<IEnumerable<TaskInfoModel>> GetSuccessorTasksAsync(
        string predecessorId,
        int? taskProjectCode = null,
        CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT
            projectid AS ProjectCode,
            id AS Id,
            name AS Name,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            parentid AS ParentId,
            predecessor AS Predecessor,
            tasktype AS TaskType,
            cost AS Cost,
            additionalcost AS AdditionalCost
        FROM tasks
        WHERE projectid = @ProjectCode
          AND predecessor LIKE CONCAT('%', @PredecessorId, '%');
        """;

        return await _db.QueryAsync<TaskInfoModel>(
            sql,
            new { PredecessorId = predecessorId, ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<ResourceInfoModel>> GetResourceByResourceIdAsync(
    int resourceId,
    CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            return Array.Empty<ResourceInfoModel>();

        const string sql = """
        SELECT
            resourceid AS Id,
            resourcename AS Name,
            CAST(COALESCE(NULLIF(maxunits, ''), '0') AS DECIMAL(18,2)) AS MaxUnit,
            role AS `Group`,
            CAST(COALESCE(NULLIF(progress, ''), '0') AS DECIMAL(18,2)) AS Progress
        FROM resources
        WHERE resourceid = @ResourceId
        ORDER BY resourcename;
        """;

        return await _db.QueryAsync<ResourceInfoModel>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<AssignmentModel>> GetAssignmentsForResourceAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            return Array.Empty<AssignmentModel>();

        const string sql = """
        SELECT
            CAST(projectcode AS SIGNED) AS ProjectCode,
            CAST(id AS SIGNED) AS Id,
            CAST(taskid AS SIGNED) AS TaskId,
            CAST(resourceid AS SIGNED) AS ResourceId,
            CAST(COALESCE(NULLIF(unit, ''), '0') AS DECIMAL(18,2)) AS Unit,
            TRUE AS IsSelected
        FROM assignments
        WHERE resourceid = @ResourceId
        ORDER BY CAST(id AS SIGNED);
        """;

        return await _db.QueryAsync<AssignmentModel>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }
    public async Task<IEnumerable<ResourceInfoModel>> GetResourcesByProjectCodeAsync(
    string projectCode,
    CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectCode))
            return Array.Empty<ResourceInfoModel>();

        const string sql = """
        SELECT
            resourceid AS Id,
            resourcename AS Name,
            CAST(COALESCE(NULLIF(maxunits, ''), '0') AS DECIMAL(18,2)) AS MaxUnit,
            role AS `Group`,
            CAST(COALESCE(NULLIF(progress, ''), '0') AS DECIMAL(18,2)) AS Progress
        FROM resources
        WHERE projectcode = @ProjectCode
        ORDER BY resourcename;
        """;

        return await _db.QueryAsync<ResourceInfoModel>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<AssignmentModel>> GetAssignmentsByProjectCodeAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectCode))
            return Array.Empty<AssignmentModel>();

        const string sql = """
        SELECT
            CAST(projectcode AS SIGNED) AS ProjectCode,
            CAST(id AS SIGNED) AS Id,
            CAST(taskid AS SIGNED) AS TaskId,
            CAST(resourceid AS SIGNED) AS ResourceId,
            CAST(COALESCE(NULLIF(unit, ''), '0') AS DECIMAL(18,2)) AS Unit,
            TRUE AS IsSelected
        FROM assignments
        WHERE projectcode = @ProjectCode
        ORDER BY CAST(id AS SIGNED);
        """;

        return await _db.QueryAsync<AssignmentModel>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }

    public async Task<IEnumerable<TaskInfoModel>> GetTasksByProjectCodeAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectCode))
            return Array.Empty<TaskInfoModel>();

        const string sql = """
        SELECT
            CAST(projectid AS SIGNED) AS ProjectCode,
            CAST(id AS SIGNED) AS Id,
            name AS Name,
            startdate AS StartDate,
            enddate AS EndDate,
            work AS Work,
            duration AS Duration,
            progress AS Progress,
            parentid AS ParentId,
            predecessor AS Predecessor,
            tasktype AS TaskType,
            cost AS Cost,
            additionalcost AS AdditionalCost
        FROM tasks
        WHERE projectid = @ProjectCode
        ORDER BY CAST(id AS SIGNED);
        """;

        return await _db.QueryAsync<TaskInfoModel>(
            sql,
            new { ProjectCode = projectCode },
            cancellationToken: cancellationToken);
    }
    public async Task<string?> GetAssignedProjectCodeForResourceAsync(int resourceId,CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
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

        return await _db.ExecuteScalarAsync<string?>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }
    public async Task<IEnumerable<TaskInfoModel>> GetTaskCollectionForResourceAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            return Array.Empty<TaskInfoModel>();

        const string sql = """
        SELECT DISTINCT
            CAST(NULLIF(t.projectid, '') AS SIGNED) AS ProjectCode,
            CAST(NULLIF(t.id, '') AS SIGNED) AS Id,
            t.name AS Name,
            t.startdate AS StartDate,
            t.enddate AS EndDate,
            t.work AS Work,
            t.duration AS Duration,
            t.progress AS Progress,
            t.parentid AS ParentId,
            t.predecessor AS Predecessor,
            t.tasktype AS TaskType,
            t.cost AS Cost,
            t.additionalcost AS AdditionalCost
        FROM assignments a
        INNER JOIN tasks t
            ON CAST(NULLIF(t.id, '') AS UNSIGNED) = a.taskid
           AND CAST(NULLIF(t.projectid, '') AS UNSIGNED) = a.projectcode
        WHERE a.resourceid = @ResourceId
        ORDER BY
            CAST(NULLIF(t.projectid, '') AS UNSIGNED),
            CAST(NULLIF(t.id, '') AS UNSIGNED);
        """;

        return await _db.QueryAsync<TaskInfoModel>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }
    public async Task<(string DependencyType, int Lag)?> GetDependencyAsync(int? successorId,string predecessorId,int? taskProjectCode = null,CancellationToken cancellationToken = default)
    {
        var projectCode = await ResolveActionProjectCodeAsync(taskProjectCode, cancellationToken);

        const string sql = """
        SELECT predecessor
        FROM tasks
        WHERE id = @Id
          AND projectid = @ProjectCode
        LIMIT 1;
        """;

        var predecessorString = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { Id = successorId, ProjectCode = projectCode },
            cancellationToken: cancellationToken);

        if (string.IsNullOrWhiteSpace(predecessorString))
            return null;

        var dependencies = predecessorString.Split(
            ',',
            StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        foreach (var dependency in dependencies)
        {
            var match = System.Text.RegularExpressions.Regex.Match(
                dependency.Trim(),
                @"^(?<id>\d+)(?<type>FS|SS|FF|SF)(?<lag>[+-]\d+)?$");

            if (!match.Success || match.Groups["id"].Value != predecessorId)
                continue;

            var lag = 0;

            if (match.Groups["lag"].Success)
                int.TryParse(match.Groups["lag"].Value, out lag);

            return (match.Groups["type"].Value, lag);
        }

        return null;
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

