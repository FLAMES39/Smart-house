using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using SmartHouse.Pages.Progresstracking.Milestones.Models;
using System.Globalization;
using static SmartHouse.Pages.Progresstracking.Milestones.Constants.MilestoneConstants;

namespace SmartHouse.Pages.Progresstracking.Milestones.Services;

public sealed class MilestoneRepository : IMilestoneRepository
{
    private readonly IDapperExecutor _db;
    private readonly ILogger<MilestoneRepository> _logger;

    public MilestoneRepository(
        IDapperExecutor db,
        ILogger<MilestoneRepository> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<MilestoneDashboardModel> GetDashboardAsync(
        string? projectId,
        bool includeAllProjects,
        CancellationToken cancellationToken = default)
    {
        var parameters = new
        {
            ProjectId = NormalizeNullable(projectId)
        };

        var projectFilter = includeAllProjects
            ? string.Empty
            : " AND pm.projectid = @ProjectId ";

        var milestoneSql = $"""
            SELECT
                CAST(COUNT(pm.autonumber) AS SIGNED) AS TotalMilestones,

                CAST(SUM(CASE 
                    WHEN UPPER(pm.status) = UPPER('Not Started') THEN 1 
                    ELSE 0 
                END) AS SIGNED) AS NotStartedMilestones,

                CAST(SUM(CASE 
                    WHEN UPPER(pm.status) = UPPER('In Progress') THEN 1 
                    ELSE 0 
                END) AS SIGNED) AS InProgressMilestones,

                CAST(SUM(CASE 
                    WHEN UPPER(pm.status) = UPPER('Completed') THEN 1 
                    ELSE 0 
                END) AS SIGNED) AS CompletedMilestones,

                CAST(SUM(CASE 
                    WHEN UPPER(pm.status) = UPPER('At Risk') OR pm.riskscore >= 70 THEN 1 
                    ELSE 0 
                END) AS SIGNED) AS AtRiskMilestones,

                CAST(SUM(CASE 
                    WHEN UPPER(pm.status) = UPPER('Delayed')
                      OR (
                            pm.plannedfinishdate IS NOT NULL 
                            AND pm.plannedfinishdate < CURDATE()
                            AND pm.progress < 100
                            AND UPPER(pm.status) NOT IN (UPPER('Completed'), UPPER('Cancelled'))
                         )
                    THEN 1 
                    ELSE 0 
                END) AS SIGNED) AS DelayedMilestones,

                COALESCE(ROUND(AVG(pm.progress), 2), 0.00) AS OverallMilestoneProgress,
                COALESCE(ROUND(AVG(pm.riskscore), 0), 0) AS AverageRiskScore,
                COALESCE(ROUND(AVG(pm.healthscore), 0), 0) AS AverageHealthScore
            FROM projectmilestones pm
            WHERE pm.isactive = 1
            {projectFilter};
            """;

        var dashboardRows = await _db.QueryAsync<MilestoneDashboardModel>(
            milestoneSql,
            parameters,
            cancellationToken: cancellationToken);

        var dashboard = dashboardRows.FirstOrDefault() ?? new MilestoneDashboardModel();

        dashboard.ProjectId = includeAllProjects
            ? string.Empty
            : parameters.ProjectId ?? string.Empty;

        dashboard.ProjectName = await GetProjectDisplayNameAsync(
            parameters.ProjectId,
            includeAllProjects,
            cancellationToken);

        var taskStats = await GetDashboardTaskStatsAsync(
            parameters.ProjectId,
            includeAllProjects,
            cancellationToken);

        dashboard.TotalLinkedTasks = taskStats.TotalLinkedTasks;
        dashboard.CompletedLinkedTasks = taskStats.CompletedLinkedTasks;
        dashboard.DelayedLinkedTasks = taskStats.DelayedLinkedTasks;

        return dashboard;
    }

    public async Task<IReadOnlyList<ProjectMilestoneModel>> GetMilestonesAsync(
        string? projectId,
        bool includeAllProjects,
        CancellationToken cancellationToken = default)
    {
        var projectFilter = includeAllProjects
            ? string.Empty
            : " AND pm.projectid = @ProjectId ";

        var sql = $"""
            SELECT
                pm.autonumber AS AutoNumber,
                pm.projectid AS ProjectId,
                pm.milestonecode AS MilestoneCode,
                pm.milestonename AS MilestoneName,
                pm.description AS Description,

                pm.plannedstartdate AS PlannedStartDate,
                pm.plannedfinishdate AS PlannedFinishDate,
                pm.baselinefinishdate AS BaselineFinishDate,
                pm.actualstartdate AS ActualStartDate,
                pm.actualfinishdate AS ActualFinishDate,

                pm.status AS Status,
                pm.priority AS Priority,
                pm.progress AS Progress,
                pm.healthscore AS HealthScore,
                pm.riskscore AS RiskScore,

                pm.ownerresourceid AS OwnerResourceId,
                pm.owneruserid AS OwnerUserId,
                r.resourcename AS OwnerResourceName,

                pm.completionpolicy AS CompletionPolicy,
                pm.completionremarks AS CompletionRemarks,

                pm.isactive AS IsActive,
                pm.islocked AS IsLocked,

                pm.createdbyuserid AS CreatedByUserId,
                pm.createdatutc AS CreatedAtUtc,
                pm.modifiedbyuserid AS ModifiedByUserId,
                pm.modifiedatutc AS ModifiedAtUtc,
                pm.completedbyuserid AS CompletedByUserId,
                pm.completedatutc AS CompletedAtUtc,
                pm.reopenedbyuserid AS ReopenedByUserId,
                pm.reopenedatutc AS ReopenedAtUtc,

                COALESCE(stats.LinkedTaskCount, 0) AS LinkedTaskCount,
                COALESCE(stats.CompletedTaskCount, 0) AS CompletedTaskCount,
                COALESCE(stats.DelayedTaskCount, 0) AS DelayedTaskCount,
                COALESCE(stats.BlockedTaskCount, 0) AS BlockedTaskCount
            FROM projectmilestones pm
            LEFT JOIN resources r
             ON r.resourceid = pm.ownerresourceid
            AND pm.projectid REGEXP '^[0-9]+$'
            AND r.projectcode = CAST(pm.projectid AS UNSIGNED)
            LEFT JOIN (
                SELECT
                    pmt.projectid,
                    pmt.milestonecode,

                    CAST(COUNT(pmt.autonumber) AS SIGNED) AS LinkedTaskCount,

                    CAST(SUM(CASE
                        WHEN UPPER(COALESCE(t.status, '')) = UPPER('Completed')
                          OR {SqlTaskProgressExpression()} >= 100
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS CompletedTaskCount,

                    CAST(SUM(CASE
                        WHEN {SqlTaskBaselineEndDateExpression()} IS NOT NULL
                         AND {SqlTaskBaselineEndDateExpression()} < CURDATE()
                         AND {SqlTaskProgressExpression()} < 100
                         AND UPPER(COALESCE(t.status, '')) NOT IN (UPPER('Completed'), UPPER('Cancelled'))
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS DelayedTaskCount,

                    CAST(SUM(CASE
                        WHEN UPPER(COALESCE(t.status, '')) LIKE '%BLOCK%'
                          OR UPPER(COALESCE(t.status, '')) LIKE '%HOLD%'
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS BlockedTaskCount
                FROM projectmilestonetasks pmt
                LEFT JOIN tasks t
                    ON t.projectid = pmt.projectid
                   AND t.id = pmt.taskid
                WHERE pmt.isactive = 1
                GROUP BY pmt.projectid, pmt.milestonecode
            ) stats
                ON stats.projectid = pm.projectid
               AND stats.milestonecode = pm.milestonecode
            WHERE pm.isactive = 1
            {projectFilter}
            ORDER BY
                CASE 
                    WHEN pm.plannedfinishdate IS NULL THEN 1 
                    ELSE 0 
                END,
                pm.plannedfinishdate ASC,
                pm.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ProjectMilestoneModel>(
            sql,
            new { ProjectId = NormalizeNullable(projectId) },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<ProjectMilestoneModel?> GetMilestoneAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        var sql = $"""
            SELECT
                pm.autonumber AS AutoNumber,
                pm.projectid AS ProjectId,
                pm.milestonecode AS MilestoneCode,
                pm.milestonename AS MilestoneName,
                pm.description AS Description,

                pm.plannedstartdate AS PlannedStartDate,
                pm.plannedfinishdate AS PlannedFinishDate,
                pm.baselinefinishdate AS BaselineFinishDate,
                pm.actualstartdate AS ActualStartDate,
                pm.actualfinishdate AS ActualFinishDate,

                pm.status AS Status,
                pm.priority AS Priority,
                pm.progress AS Progress,
                pm.healthscore AS HealthScore,
                pm.riskscore AS RiskScore,

                pm.ownerresourceid AS OwnerResourceId,
                pm.owneruserid AS OwnerUserId,
                r.resourcename AS OwnerResourceName,

                pm.completionpolicy AS CompletionPolicy,
                pm.completionremarks AS CompletionRemarks,

                pm.isactive AS IsActive,
                pm.islocked AS IsLocked,

                pm.createdbyuserid AS CreatedByUserId,
                pm.createdatutc AS CreatedAtUtc,
                pm.modifiedbyuserid AS ModifiedByUserId,
                pm.modifiedatutc AS ModifiedAtUtc,
                pm.completedbyuserid AS CompletedByUserId,
                pm.completedatutc AS CompletedAtUtc,
                pm.reopenedbyuserid AS ReopenedByUserId,
                pm.reopenedatutc AS ReopenedAtUtc,

                COALESCE(stats.LinkedTaskCount, 0) AS LinkedTaskCount,
                COALESCE(stats.CompletedTaskCount, 0) AS CompletedTaskCount,
                COALESCE(stats.DelayedTaskCount, 0) AS DelayedTaskCount,
                COALESCE(stats.BlockedTaskCount, 0) AS BlockedTaskCount
            FROM projectmilestones pm
            LEFT JOIN resources r
             ON r.resourceid = pm.ownerresourceid
            AND pm.projectid REGEXP '^[0-9]+$'
            AND r.projectcode = CAST(pm.projectid AS UNSIGNED)
            LEFT JOIN (
                SELECT
                    pmt.projectid,
                    pmt.milestonecode,

                    CAST(COUNT(pmt.autonumber) AS SIGNED) AS LinkedTaskCount,

                    CAST(SUM(CASE
                        WHEN UPPER(COALESCE(t.status, '')) = UPPER('Completed')
                          OR {SqlTaskProgressExpression()} >= 100
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS CompletedTaskCount,

                    CAST(SUM(CASE
                        WHEN {SqlTaskBaselineEndDateExpression()} IS NOT NULL
                         AND {SqlTaskBaselineEndDateExpression()} < CURDATE()
                         AND {SqlTaskProgressExpression()} < 100
                         AND UPPER(COALESCE(t.status, '')) NOT IN (UPPER('Completed'), UPPER('Cancelled'))
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS DelayedTaskCount,

                    CAST(SUM(CASE
                        WHEN UPPER(COALESCE(t.status, '')) LIKE '%BLOCK%'
                          OR UPPER(COALESCE(t.status, '')) LIKE '%HOLD%'
                        THEN 1 ELSE 0
                    END) AS SIGNED) AS BlockedTaskCount
                FROM projectmilestonetasks pmt
                LEFT JOIN tasks t
                    ON t.projectid = pmt.projectid
                   AND t.id = pmt.taskid
                WHERE pmt.isactive = 1
                GROUP BY pmt.projectid, pmt.milestonecode
            ) stats
                ON stats.projectid = pm.projectid
               AND stats.milestonecode = pm.milestonecode
            WHERE pm.projectid = @ProjectId
              AND pm.milestonecode = @MilestoneCode
              AND pm.isactive = 1
            LIMIT 1;
            """;

        var rows = await _db.QueryAsync<ProjectMilestoneModel>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault();
    }

    public async Task<IReadOnlyList<MilestoneTaskModel>> GetMilestoneTasksAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        var sql = $"""
            SELECT
                pmt.autonumber AS AutoNumber,
                pmt.projectid AS ProjectId,
                pmt.milestonecode AS MilestoneCode,

                pmt.taskid AS TaskId,
                pmt.parenttaskid AS ParentTaskId,

                COALESCE(t.name, '') AS TaskName,
                COALESCE(parentTask.name, '') AS ParentTaskName,

                COALESCE(t.status, '') AS Status,
                COALESCE(t.`Priority`, '') AS Priority,

                {SqlTaskProgressExpression()} AS Progress,
                {SqlTaskDecimalExpression("t.baselineduration")} AS BaselineDuration,
                {SqlTaskDecimalExpression("t.baselineworkhrs")} AS BaselineWorkHours,
                {SqlTaskDecimalExpression("t.baselinecost")} AS BaselineCost,
                COALESCE(t.additionalcost, 0.00) AS AdditionalCost,

                {SqlTaskBaselineStartDateExpression()} AS BaselineStartDate,
                {SqlTaskBaselineEndDateExpression()} AS BaselineEndDate,

                pmt.linktype AS LinkType,
                pmt.weight AS Weight,
                pmt.contributesprogress AS ContributesProgress,
                pmt.isactive AS IsActive,

                assignment.ResourceId AS ResourceId,
                r.resourcename AS ResourceName,

                pmt.linkedbyuserid AS LinkedByUserId,
                pmt.linkedatutc AS LinkedAtUtc
            FROM projectmilestonetasks pmt
            INNER JOIN tasks t
                ON t.projectid = pmt.projectid
               AND t.id = pmt.taskid
            LEFT JOIN tasks parentTask
                ON parentTask.projectid = pmt.projectid
               AND parentTask.id = pmt.parenttaskid
            LEFT JOIN (
                SELECT
                    a.ProjectCode,
                    a.TaskId,
                    MIN(a.ResourceId) AS ResourceId
                FROM assignments a
                WHERE a.isactive = 1
                  AND UPPER(COALESCE(a.allocationstatus, 'Active')) = UPPER('Active')
                GROUP BY a.ProjectCode, a.TaskId
            ) assignment
                ON t.projectid REGEXP '^[0-9]+$'
               AND t.id REGEXP '^[0-9]+$'
               AND assignment.ProjectCode = CAST(t.projectid AS UNSIGNED)
               AND assignment.TaskId = CAST(t.id AS UNSIGNED)
            LEFT JOIN resources r
             ON r.resourceid = assignment.ResourceId
            AND t.projectid REGEXP '^[0-9]+$'
            AND r.projectcode = CAST(t.projectid AS UNSIGNED)
            WHERE pmt.projectid = @ProjectId
              AND pmt.milestonecode = @MilestoneCode
              AND pmt.isactive = 1
            ORDER BY
                CASE 
                    WHEN pmt.parenttaskid IS NULL OR pmt.parenttaskid = '' THEN 0 
                    ELSE 1 
                END,
                pmt.parenttaskid,
                t.id;
            """;

        var rows = await _db.QueryAsync<MilestoneTaskModel>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<MilestoneHistoryModel>> GetMilestoneHistoryAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                projectid AS ProjectId,
                milestonecode AS MilestoneCode,
                actiontype AS ActionType,
                oldstatus AS OldStatus,
                newstatus AS NewStatus,
                fieldname AS FieldName,
                oldvalue AS OldValue,
                newvalue AS NewValue,
                remarks AS Remarks,
                performedbyuserid AS PerformedByUserId,
                performedatutc AS PerformedAtUtc,
                source AS Source
            FROM projectmilestonehistory
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
            ORDER BY performedatutc DESC, autonumber DESC;
            """;

        var rows = await _db.QueryAsync<MilestoneHistoryModel>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<bool> MilestoneExistsAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        const string sql = """
            SELECT CAST(COUNT(*) AS SIGNED) AS CountValue
            FROM projectmilestones
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND isactive = 1;
            """;

        var rows = await _db.QueryAsync<ScalarIntRow>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault()?.CountValue > 0;
    }

    public async Task<bool> TaskExistsAsync(
        string projectId,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        taskId = NormalizeRequired(taskId);

        const string sql = """
            SELECT CAST(COUNT(*) AS SIGNED) AS CountValue
            FROM tasks
            WHERE projectid = @ProjectId
              AND id = @TaskId;
            """;

        var rows = await _db.QueryAsync<ScalarIntRow>(
            sql,
            new
            {
                ProjectId = projectId,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault()?.CountValue > 0;
    }

    public async Task<bool> IsTaskLinkedAsync(
        string projectId,
        string milestoneCode,
        string taskId,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);
        taskId = NormalizeRequired(taskId);

        const string sql = """
            SELECT CAST(COUNT(*) AS SIGNED) AS CountValue
            FROM projectmilestonetasks
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND taskid = @TaskId
              AND isactive = 1;
            """;

        var rows = await _db.QueryAsync<ScalarIntRow>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault()?.CountValue > 0;
    }

    public async Task<string> GenerateNextMilestoneCodeAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);

        const string sql = """
            SELECT
                COALESCE(MAX(CAST(SUBSTRING(milestonecode, 4) AS UNSIGNED)), 0) + 1 AS NextNumber
            FROM projectmilestones
            WHERE projectid = @ProjectId
              AND milestonecode REGEXP '^MS-[0-9]+$';
            """;

        var rows = await _db.QueryAsync<NextMilestoneNumberRow>(
            sql,
            new { ProjectId = projectId },
            cancellationToken: cancellationToken);

        var nextNumber = rows.FirstOrDefault()?.NextNumber ?? 1;

        return $"MS-{nextNumber.ToString("0000", CultureInfo.InvariantCulture)}";
    }

    public Task<int> CreateMilestoneAsync(
        CreateMilestoneRequest request,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        milestoneCode = NormalizeRequired(milestoneCode);

        const string sql = """
            INSERT INTO projectmilestones
            (
                projectid,
                milestonecode,
                milestonename,
                description,

                plannedstartdate,
                plannedfinishdate,
                baselinefinishdate,

                status,
                priority,

                progress,
                healthscore,
                riskscore,

                ownerresourceid,
                owneruserid,

                completionpolicy,

                isactive,
                islocked,

                createdbyuserid,
                createdatutc
            )
            VALUES
            (
                @ProjectId,
                @MilestoneCode,
                @MilestoneName,
                @Description,

                @PlannedStartDate,
                @PlannedFinishDate,
                @BaselineFinishDate,

                @Status,
                @Priority,

                0.00,
                0,
                0,

                @OwnerResourceId,
                @OwnerUserId,

                @CompletionPolicy,

                1,
                0,

                @CreatedByUserId,
                UTC_TIMESTAMP()
            );
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(request.ProjectId),
                MilestoneCode = milestoneCode,
                MilestoneName = NormalizeRequired(request.MilestoneName),
                Description = NormalizeNullable(request.Description),

                request.PlannedStartDate,
                request.PlannedFinishDate,
                request.BaselineFinishDate,

                Status = MilestoneStatuses.NotStarted,
                Priority = NormalizeRequired(request.Priority),

                request.OwnerResourceId,
                OwnerUserId = request.OwnerResourceId.HasValue
                    ? request.OwnerResourceId.Value.ToString(CultureInfo.InvariantCulture)
                    : null,

                CompletionPolicy = NormalizeRequired(request.CompletionPolicy),
                CreatedByUserId = NormalizeRequired(request.CreatedByUserId)
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> UpdateMilestoneAsync(
        UpdateMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string sql = """
            UPDATE projectmilestones
            SET
                milestonename = @MilestoneName,
                description = @Description,

                plannedstartdate = @PlannedStartDate,
                plannedfinishdate = @PlannedFinishDate,
                baselinefinishdate = @BaselineFinishDate,

                status = @Status,
                priority = @Priority,

                ownerresourceid = @OwnerResourceId,
                owneruserid = @OwnerUserId,

                completionpolicy = @CompletionPolicy,

                modifiedbyuserid = @ModifiedByUserId,
                modifiedatutc = UTC_TIMESTAMP()
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND isactive = 1
              AND islocked = 0;
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(request.ProjectId),
                MilestoneCode = NormalizeRequired(request.MilestoneCode),
                MilestoneName = NormalizeRequired(request.MilestoneName),
                Description = NormalizeNullable(request.Description),

                request.PlannedStartDate,
                request.PlannedFinishDate,
                request.BaselineFinishDate,

                Status = NormalizeRequired(request.Status),
                Priority = NormalizeRequired(request.Priority),

                request.OwnerResourceId,
                OwnerUserId = request.OwnerResourceId.HasValue
                    ? request.OwnerResourceId.Value.ToString(CultureInfo.InvariantCulture)
                    : null,

                CompletionPolicy = NormalizeRequired(request.CompletionPolicy),
                ModifiedByUserId = NormalizeRequired(request.ModifiedByUserId)
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> LinkTaskAsync(
        LinkMilestoneTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string sql = """
            INSERT INTO projectmilestonetasks
            (
                projectid,
                milestonecode,
                taskid,
                parenttaskid,
                linktype,
                weight,
                contributesprogress,
                isactive,
                linkedbyuserid,
                linkedatutc
            )
            VALUES
            (
                @ProjectId,
                @MilestoneCode,
                @TaskId,
                @ParentTaskId,
                @LinkType,
                @Weight,
                @ContributesProgress,
                1,
                @LinkedByUserId,
                UTC_TIMESTAMP()
            );
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(request.ProjectId),
                MilestoneCode = NormalizeRequired(request.MilestoneCode),
                TaskId = NormalizeRequired(request.TaskId),
                ParentTaskId = NormalizeNullable(request.ParentTaskId),
                LinkType = NormalizeRequired(request.LinkType),
                request.Weight,
                request.ContributesProgress,
                LinkedByUserId = NormalizeRequired(request.LinkedByUserId)
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> RemoveLinkedTaskAsync(
        string projectId,
        string milestoneCode,
        string taskId,
        string removedByUserId,
        string removalReason,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);
        taskId = NormalizeRequired(taskId);
        removedByUserId = NormalizeRequired(removedByUserId);
        removalReason = NormalizeRequired(removalReason);

        const string sql = """
            UPDATE projectmilestonetasks
            SET
                isactive = 0,
                removedbyuserid = @RemovedByUserId,
                removedatutc = UTC_TIMESTAMP(),
                removalreason = @RemovalReason
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND taskid = @TaskId
              AND isactive = 1;
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                TaskId = taskId,
                RemovedByUserId = removedByUserId,
                RemovalReason = removalReason
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> CompleteMilestoneAsync(
        CompleteMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string sql = """
            UPDATE projectmilestones
            SET
                status = @Status,
                progress = 100.00,
                healthscore = 100,
                riskscore = 0,
                actualfinishdate = COALESCE(actualfinishdate, CURDATE()),
                completionremarks = @CompletionRemarks,
                completedbyuserid = @CompletedByUserId,
                completedatutc = UTC_TIMESTAMP(),
                modifiedbyuserid = @CompletedByUserId,
                modifiedatutc = UTC_TIMESTAMP()
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND isactive = 1
              AND UPPER(status) <> UPPER('Completed');
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(request.ProjectId),
                MilestoneCode = NormalizeRequired(request.MilestoneCode),
                Status = MilestoneStatuses.Completed,
                CompletionRemarks = NormalizeNullable(request.CompletionRemarks),
                CompletedByUserId = NormalizeRequired(request.CompletedByUserId)
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> ReopenMilestoneAsync(
        ReopenMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        const string sql = """
            UPDATE projectmilestones
            SET
                status = @Status,
                actualfinishdate = NULL,
                reopenedbyuserid = @ReopenedByUserId,
                reopenedatutc = UTC_TIMESTAMP(),
                modifiedbyuserid = @ReopenedByUserId,
                modifiedatutc = UTC_TIMESTAMP(),
                islocked = 0
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND isactive = 1
              AND UPPER(status) = UPPER('Completed');
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(request.ProjectId),
                MilestoneCode = NormalizeRequired(request.MilestoneCode),
                Status = MilestoneStatuses.Reopened,
                ReopenedByUserId = NormalizeRequired(request.ReopenedByUserId)
            },
            cancellationToken: cancellationToken);
    }

    public async Task<int> RefreshMilestoneComputedValuesAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        var stats = await GetMilestoneComputedStatsAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (stats is null)
            return 0;

        var computedProgress = ClampDecimal(stats.Progress, 0, 100);
        var riskScore = CalculateRiskScore(stats);
        var healthScore = CalculateHealthScore(computedProgress, riskScore);
        var status = CalculateMilestoneStatus(stats, computedProgress, riskScore);

        const string sql = """
            UPDATE projectmilestones
            SET
                progress = @Progress,
                riskscore = @RiskScore,
                healthscore = @HealthScore,
                status = @Status,
                actualstartdate = CASE
                    WHEN actualstartdate IS NULL 
                     AND @Progress > 0
                    THEN CURDATE()
                    ELSE actualstartdate
                END,
                modifiedatutc = UTC_TIMESTAMP()
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND isactive = 1;
            """;

        return await _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                Progress = computedProgress,
                RiskScore = riskScore,
                HealthScore = healthScore,
                Status = status
            },
            cancellationToken: cancellationToken);
    }

    public Task<int> InsertHistoryAsync(
        MilestoneHistoryModel history,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(history);

        const string sql = """
            INSERT INTO projectmilestonehistory
            (
                projectid,
                milestonecode,
                actiontype,
                oldstatus,
                newstatus,
                fieldname,
                oldvalue,
                newvalue,
                remarks,
                performedbyuserid,
                performedatutc,
                source
            )
            VALUES
            (
                @ProjectId,
                @MilestoneCode,
                @ActionType,
                @OldStatus,
                @NewStatus,
                @FieldName,
                @OldValue,
                @NewValue,
                @Remarks,
                @PerformedByUserId,
                UTC_TIMESTAMP(),
                @Source
            );
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                ProjectId = NormalizeRequired(history.ProjectId),
                MilestoneCode = NormalizeRequired(history.MilestoneCode),
                ActionType = NormalizeRequired(history.ActionType),
                OldStatus = NormalizeNullable(history.OldStatus),
                NewStatus = NormalizeNullable(history.NewStatus),
                FieldName = NormalizeNullable(history.FieldName),
                OldValue = NormalizeNullable(history.OldValue),
                NewValue = NormalizeNullable(history.NewValue),
                Remarks = NormalizeNullable(history.Remarks),
                PerformedByUserId = NormalizeNullable(history.PerformedByUserId),
                Source = string.IsNullOrWhiteSpace(history.Source)
                    ? "MilestoneModule"
                    : history.Source.Trim()
            },
            cancellationToken: cancellationToken);
    }

    private async Task<DashboardTaskStatsRow> GetDashboardTaskStatsAsync(
        string? projectId,
        bool includeAllProjects,
        CancellationToken cancellationToken)
    {
        var projectFilter = includeAllProjects
            ? string.Empty
            : " AND pmt.projectid = @ProjectId ";

        var sql = $"""
            SELECT
                CAST(COUNT(DISTINCT CONCAT(pmt.projectid, ':', pmt.taskid)) AS SIGNED) AS TotalLinkedTasks,

                CAST(COUNT(DISTINCT CASE
                    WHEN UPPER(COALESCE(t.status, '')) = UPPER('Completed')
                      OR {SqlTaskProgressExpression()} >= 100
                    THEN CONCAT(pmt.projectid, ':', pmt.taskid)
                    ELSE NULL
                END) AS SIGNED) AS CompletedLinkedTasks,

                CAST(COUNT(DISTINCT CASE
                    WHEN {SqlTaskBaselineEndDateExpression()} IS NOT NULL
                     AND {SqlTaskBaselineEndDateExpression()} < CURDATE()
                     AND {SqlTaskProgressExpression()} < 100
                     AND UPPER(COALESCE(t.status, '')) NOT IN (UPPER('Completed'), UPPER('Cancelled'))
                    THEN CONCAT(pmt.projectid, ':', pmt.taskid)
                    ELSE NULL
                END) AS SIGNED) AS DelayedLinkedTasks
            FROM projectmilestonetasks pmt
            INNER JOIN tasks t
                ON t.projectid = pmt.projectid
               AND t.id = pmt.taskid
            WHERE pmt.isactive = 1
            {projectFilter};
            """;

        var rows = await _db.QueryAsync<DashboardTaskStatsRow>(
            sql,
            new { ProjectId = NormalizeNullable(projectId) },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault() ?? new DashboardTaskStatsRow();
    }

    private async Task<MilestoneComputedStatsRow?> GetMilestoneComputedStatsAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT
                pm.status AS CurrentStatus,
                pm.plannedstartdate AS PlannedStartDate,
                pm.plannedfinishdate AS PlannedFinishDate,

                CAST(COUNT(pmt.autonumber) AS SIGNED) AS ActiveTaskCount,

                CAST(SUM(CASE
                    WHEN UPPER(COALESCE(t.status, '')) = UPPER('Completed')
                      OR {SqlTaskProgressExpression()} >= 100
                    THEN 1 ELSE 0
                END) AS SIGNED) AS CompletedTaskCount,

                CAST(SUM(CASE
                    WHEN {SqlTaskBaselineEndDateExpression()} IS NOT NULL
                     AND {SqlTaskBaselineEndDateExpression()} < CURDATE()
                     AND {SqlTaskProgressExpression()} < 100
                     AND UPPER(COALESCE(t.status, '')) NOT IN (UPPER('Completed'), UPPER('Cancelled'))
                    THEN 1 ELSE 0
                END) AS SIGNED) AS DelayedTaskCount,

                CAST(SUM(CASE
                    WHEN UPPER(COALESCE(t.status, '')) LIKE '%BLOCK%'
                      OR UPPER(COALESCE(t.status, '')) LIKE '%HOLD%'
                    THEN 1 ELSE 0
                END) AS SIGNED) AS BlockedTaskCount,

                COALESCE(
                    ROUND(
                        SUM(CASE
                            WHEN pmt.contributesprogress = 1 
                            THEN {SqlTaskProgressExpression()} * pmt.weight
                            ELSE 0
                        END)
                        /
                        NULLIF(SUM(CASE
                            WHEN pmt.contributesprogress = 1 
                            THEN pmt.weight
                            ELSE 0
                        END), 0),
                    2),
                0.00) AS Progress,

                COALESCE(MAX(CASE
                    WHEN UPPER(COALESCE(t.`Priority`, '')) = UPPER('Critical') THEN 30
                    WHEN UPPER(COALESCE(t.`Priority`, '')) = UPPER('High') THEN 20
                    WHEN UPPER(COALESCE(t.`Priority`, '')) = UPPER('Medium') THEN 10
                    WHEN UPPER(COALESCE(t.`Priority`, '')) = UPPER('Low') THEN 5
                    ELSE 0
                END), 0) AS MaxTaskPriorityRisk
            FROM projectmilestones pm
            LEFT JOIN projectmilestonetasks pmt
                ON pmt.projectid = pm.projectid
               AND pmt.milestonecode = pm.milestonecode
               AND pmt.isactive = 1
            LEFT JOIN tasks t
                ON t.projectid = pmt.projectid
               AND t.id = pmt.taskid
            WHERE pm.projectid = @ProjectId
              AND pm.milestonecode = @MilestoneCode
              AND pm.isactive = 1
            GROUP BY
                pm.status,
                pm.plannedstartdate,
                pm.plannedfinishdate
            LIMIT 1;
            """;

        var rows = await _db.QueryAsync<MilestoneComputedStatsRow>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault();
    }

    private async Task<string> GetProjectDisplayNameAsync(
        string? projectId,
        bool includeAllProjects,
        CancellationToken cancellationToken)
    {
        if (includeAllProjects)
            return "All Projects";

        if (string.IsNullOrWhiteSpace(projectId))
            return string.Empty;

        const string sql = """
            SELECT COALESCE(projectname, projectid, '') AS Value
            FROM projects
            WHERE projectid = @ProjectId
            LIMIT 1;
            """;

        var rows = await _db.QueryAsync<ScalarStringRow>(
            sql,
            new { ProjectId = projectId },
            cancellationToken: cancellationToken);

        return rows.FirstOrDefault()?.Value ?? projectId;
    }
    public async Task<IReadOnlyList<AvailableMilestoneTaskModel>> GetAvailableTasksForMilestoneAsync(
    string projectId,
    string milestoneCode,
    CancellationToken cancellationToken = default)
    {
        projectId = NormalizeRequired(projectId);
        milestoneCode = NormalizeRequired(milestoneCode);

        var sql = $"""
        SELECT
            t.projectid AS ProjectId,
            t.id AS TaskId,
            NULLIF(t.parentid, '') AS ParentTaskId,

            COALESCE(t.name, '') AS TaskName,
            COALESCE(parentTask.name, '') AS ParentTaskName,

            COALESCE(t.status, '') AS Status,
            COALESCE(t.`Priority`, '') AS Priority,

            {SqlTaskProgressExpression()} AS Progress,
            {SqlTaskDecimalExpression("t.work")} AS Work,

            {SqlTaskStartDateExpression()} AS StartDate,
            {SqlTaskEndDateExpression()} AS EndDate,

            assignment.ResourceId AS ResourceId,
            r.resourcename AS ResourceName
        FROM tasks t
        LEFT JOIN tasks parentTask
            ON parentTask.projectid = t.projectid
           AND parentTask.id = t.parentid
        LEFT JOIN projectmilestonetasks pmt
            ON pmt.projectid = t.projectid
           AND pmt.taskid = t.id
           AND pmt.milestonecode = @MilestoneCode
           AND pmt.isactive = 1
        LEFT JOIN (
            SELECT
                a.ProjectCode,
                a.TaskId,
                MIN(a.ResourceId) AS ResourceId
            FROM assignments a
            WHERE a.isactive = 1
              AND UPPER(COALESCE(a.allocationstatus, 'Active')) = UPPER('Active')
            GROUP BY a.ProjectCode, a.TaskId
        ) assignment
            ON t.projectid REGEXP '^[0-9]+$'
           AND t.id REGEXP '^[0-9]+$'
           AND assignment.ProjectCode = CAST(t.projectid AS UNSIGNED)
           AND assignment.TaskId = CAST(t.id AS UNSIGNED)
        LEFT JOIN resources r
            ON r.resourceid = assignment.ResourceId
           AND t.projectid REGEXP '^[0-9]+$'
           AND r.projectcode = CAST(t.projectid AS UNSIGNED)
        WHERE t.projectid = @ProjectId
          AND pmt.autonumber IS NULL
        ORDER BY
            CASE 
                WHEN NULLIF(t.parentid, '') IS NULL THEN 0
                ELSE 1
            END,
            t.parentid,
            {SqlTaskEndDateExpression()},
            t.id;
        """;

        var rows = await _db.QueryAsync<AvailableMilestoneTaskModel>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    private static int CalculateRiskScore(
        MilestoneComputedStatsRow stats)
    {
        var riskScore = 0;

        if (stats.ActiveTaskCount <= 0)
            riskScore += 15;

        riskScore += ClampInt(stats.MaxTaskPriorityRisk, 0, 30);

        if (stats.BlockedTaskCount > 0)
            riskScore += 25;

        if (stats.DelayedTaskCount > 0)
            riskScore += 30;

        if (stats.PlannedFinishDate.HasValue)
        {
            var daysToFinish = (stats.PlannedFinishDate.Value.Date - DateTime.Today).TotalDays;

            if (daysToFinish < 0 && stats.Progress < 100)
            {
                riskScore += 25;
            }
            else if (daysToFinish <= 3 && stats.Progress < 90)
            {
                riskScore += 20;
            }
            else if (daysToFinish <= 7 && stats.Progress < 75)
            {
                riskScore += 15;
            }
        }

        if (stats.Progress > 0 && stats.Progress < 25)
            riskScore += 10;

        if (stats.Progress >= 100)
            riskScore -= 20;

        return ClampInt(riskScore, 0, 100);
    }

    private static int CalculateHealthScore(
        decimal progress,
        int riskScore)
    {
        var health = (progress * 0.55m) + ((100 - riskScore) * 0.45m);

        return ClampInt((int)Math.Round(health, MidpointRounding.AwayFromZero), 0, 100);
    }

    private static string CalculateMilestoneStatus(
        MilestoneComputedStatsRow stats,
        decimal progress,
        int riskScore)
    {
        if (stats.CurrentStatus.Equals(MilestoneStatuses.Completed, StringComparison.OrdinalIgnoreCase))
            return MilestoneStatuses.Completed;

        if (stats.CurrentStatus.Equals(MilestoneStatuses.Cancelled, StringComparison.OrdinalIgnoreCase))
            return MilestoneStatuses.Cancelled;

        if (progress >= 100)
            return MilestoneStatuses.InProgress;

        if (stats.DelayedTaskCount > 0)
            return MilestoneStatuses.Delayed;

        if (stats.PlannedFinishDate.HasValue &&
            stats.PlannedFinishDate.Value.Date < DateTime.Today &&
            progress < 100)
        {
            return MilestoneStatuses.Delayed;
        }

        if (riskScore >= 70)
            return MilestoneStatuses.AtRisk;

        if (progress > 0 || stats.CompletedTaskCount > 0)
            return MilestoneStatuses.InProgress;

        return MilestoneStatuses.NotStarted;
    }

    private static string SqlTaskProgressExpression()
    {
        return """
        COALESCE(
            CAST(
                NULLIF(
                    REPLACE(
                        REPLACE(
                            REPLACE(
                                REPLACE(COALESCE(t.progress, '0'), '%', ''),
                            ',', ''),
                        'Ksh', ''),
                    ' ', ''),
                ''
                ) AS DECIMAL(18,2)
            ),
        0.00)
        """;
    }
    private static string SqlTaskStartDateExpression()
    {
        return """
    COALESCE(
        STR_TO_DATE(NULLIF(t.startdate, ''), '%Y-%m-%d'),
        STR_TO_DATE(NULLIF(t.startdate, ''), '%d/%m/%Y'),
        STR_TO_DATE(NULLIF(t.startdate, ''), '%m/%d/%Y'),
        STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%Y-%m-%d'),
        STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%d/%m/%Y'),
        STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%m/%d/%Y')
    )
    """;
    }

    private static string SqlTaskEndDateExpression()
    {
        return """
    COALESCE(
        STR_TO_DATE(NULLIF(t.enddate, ''), '%Y-%m-%d'),
        STR_TO_DATE(NULLIF(t.enddate, ''), '%d/%m/%Y'),
        STR_TO_DATE(NULLIF(t.enddate, ''), '%m/%d/%Y'),
        STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%Y-%m-%d'),
        STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%d/%m/%Y'),
        STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%m/%d/%Y')
    )
    """;
    }
    private static string SqlTaskDecimalExpression(
        string columnName)
    {
        return $"""
        COALESCE(
            CAST(
                NULLIF(
                    REPLACE(
                        REPLACE(
                            REPLACE(
                                REPLACE(COALESCE({columnName}, '0'), '%', ''),
                            ',', ''),
                        'Ksh', ''),
                    ' ', ''),
                ''
                ) AS DECIMAL(18,2)
            ),
        0.00)
        """;
    }

    private static string SqlTaskBaselineStartDateExpression()
    {
        return """
        COALESCE(
            STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%Y-%m-%d'),
            STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%d/%m/%Y'),
            STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%m/%d/%Y'),
            STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%d %b %Y'),
            STR_TO_DATE(NULLIF(t.baselinestartdate, ''), '%d %M %Y')
        )
        """;
    }

    private static string SqlTaskBaselineEndDateExpression()
    {
        return """
        COALESCE(
            STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%Y-%m-%d'),
            STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%d/%m/%Y'),
            STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%m/%d/%Y'),
            STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%d %b %Y'),
            STR_TO_DATE(NULLIF(t.baselineenddate, ''), '%d %M %Y')
        )
        """;
    }

    private static string NormalizeRequired(
        string? value)
    {
        value = value?.Trim();

        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException("A required value was not provided.");

        return value;
    }

    private static string? NormalizeNullable(
        string? value)
    {
        value = value?.Trim();

        return string.IsNullOrWhiteSpace(value)
            ? null
            : value;
    }

    private static decimal ClampDecimal(
        decimal value,
        decimal min,
        decimal max)
    {
        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private static int ClampInt(
        int value,
        int min,
        int max)
    {
        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private sealed class ScalarIntRow
    {
        public int CountValue { get; set; }
    }

    private sealed class ScalarStringRow
    {
        public string Value { get; set; } = string.Empty;
    }

    private sealed class NextMilestoneNumberRow
    {
        public int NextNumber { get; set; }
    }

    private sealed class DashboardTaskStatsRow
    {
        public int TotalLinkedTasks { get; set; }
        public int CompletedLinkedTasks { get; set; }
        public int DelayedLinkedTasks { get; set; }
    }

    private sealed class MilestoneComputedStatsRow
    {
        public string CurrentStatus { get; set; } = string.Empty;

        public DateTime? PlannedStartDate { get; set; }
        public DateTime? PlannedFinishDate { get; set; }

        public int ActiveTaskCount { get; set; }
        public int CompletedTaskCount { get; set; }
        public int DelayedTaskCount { get; set; }
        public int BlockedTaskCount { get; set; }

        public decimal Progress { get; set; }
        public int MaxTaskPriorityRisk { get; set; }
    }
}