using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Database.Interface;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskReopenApprovalQueryRepository
    : ITaskReopenApprovalQueryRepository
{
    private readonly IDapperExecutor _db;

    public TaskReopenApprovalQueryRepository(IDapperExecutor db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public Task<TaskReopenApprovalSnapshot?> GetSnapshotAsync(
        string requestNo,
        string currentRoleCode,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNo);
        ArgumentException.ThrowIfNullOrWhiteSpace(currentRoleCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(appCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        const string sql = """
            SELECT
                r.requestno AS RequestNo,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', r.taskid)) AS TaskName,
                r.requeststatus AS RequestStatus,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                COALESCE(NULLIF(TRIM(wr.roledsc), ''), r.currentrolecode) AS CurrentRoleName,
                r.submittedversion AS SubmittedVersion,
                r.previousprogress AS PreviousProgress,
                r.targetprogress AS TargetProgress,
                r.reasoncode AS ReasonCode,
                r.reason AS Reason,
                r.impactstatement AS ImpactStatement,
                r.requestedbyuserid AS RequestedByUserId,
                COALESCE(
                    NULLIF(TRIM(requester.fullname), ''),
                    NULLIF(TRIM(requester.username), ''),
                    r.requestedbyuserid
                ) AS RequestedByName,
                r.requestedatutc AS RequestedAtUtc,
                r.approvallevel AS ApprovalLevel,
                r.rowversion AS RowVersion,
                COALESCE(s.executionstate, 'Completed') AS ExecutionState,
                COALESCE(s.executionphase, 'Closure') AS ExecutionPhase,
                COALESCE(s.version, r.submittedversion) AS ExecutionVersion,
                COALESCE(t.status, '') AS LegacyTaskStatus,
                STR_TO_DATE(NULLIF(TRIM(t.startdate), ''), '%Y-%m-%d') AS TaskStartDate,
                STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d') AS TaskEndDate,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,4)) AS DurationDays,
                CAST(COALESCE(NULLIF(TRIM(t.work), ''), '0') AS DECIMAL(18,4)) AS TaskWork,
                (
                    SELECT COUNT(1)
                    FROM taskreopenrequest request_history
                    WHERE request_history.projectcode = r.projectcode
                      AND request_history.taskid = r.taskid
                ) AS ReopenRequestCount
            FROM taskreopenrequest r
            INNER JOIN tasks t
                ON t.projectid = r.projectcode
               AND t.id = r.taskid
            LEFT JOIN taskexecutionstate s
                ON s.projectcode = r.projectcode
               AND s.taskid = r.taskid
            LEFT JOIN workflowroles wr
                ON wr.rolecode = r.currentrolecode
            LEFT JOIN users requester
                ON requester.userid = r.requestedbyuserid
               AND requester.appcode = @AppCode
               AND (
                    requester.databasecode = @DatabaseCode
                    OR requester.databasecode IS NULL
                    OR requester.databasecode = ''
               )
            WHERE r.requestno = @RequestNo
              AND r.requeststatus = 'Pending'
              AND r.currentrolecode = @CurrentRoleCode
            ORDER BY requester.id DESC
            LIMIT 1;
            """;

        return _db.QueryFirstOrDefaultAsync<TaskReopenApprovalSnapshot>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                CurrentRoleCode = currentRoleCode.Trim(),
                AppCode = appCode.Trim(),
                DatabaseCode = databaseCode.Trim()
            },
            cancellationToken: cancellationToken);
    }

    public Task<TaskReopenApprovalSnapshot?> GetActionedSnapshotAsync(
        string requestNo,
        string actionedByUserId,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNo);
        ArgumentException.ThrowIfNullOrWhiteSpace(actionedByUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(appCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        const string sql = """
            SELECT
                r.requestno AS RequestNo,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', r.taskid)) AS TaskName,
                r.requeststatus AS RequestStatus,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                COALESCE(NULLIF(TRIM(wr.roledsc), ''), r.currentrolecode) AS CurrentRoleName,
                r.submittedversion AS SubmittedVersion,
                r.previousprogress AS PreviousProgress,
                r.targetprogress AS TargetProgress,
                r.reasoncode AS ReasonCode,
                r.reason AS Reason,
                r.impactstatement AS ImpactStatement,
                r.requestedbyuserid AS RequestedByUserId,
                COALESCE(
                    NULLIF(TRIM(requester.fullname), ''),
                    NULLIF(TRIM(requester.username), ''),
                    r.requestedbyuserid
                ) AS RequestedByName,
                r.requestedatutc AS RequestedAtUtc,
                r.approvallevel AS ApprovalLevel,
                r.rowversion AS RowVersion,
                COALESCE(s.executionstate, 'Completed') AS ExecutionState,
                COALESCE(s.executionphase, 'Closure') AS ExecutionPhase,
                COALESCE(s.version, r.submittedversion) AS ExecutionVersion,
                COALESCE(t.status, '') AS LegacyTaskStatus,
                STR_TO_DATE(NULLIF(TRIM(t.startdate), ''), '%Y-%m-%d') AS TaskStartDate,
                STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d') AS TaskEndDate,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,4)) AS DurationDays,
                CAST(COALESCE(NULLIF(TRIM(t.work), ''), '0') AS DECIMAL(18,4)) AS TaskWork,
                (
                    SELECT COUNT(1)
                    FROM taskreopenrequest request_history
                    WHERE BINARY request_history.projectcode = BINARY r.projectcode
                      AND CAST(request_history.taskid AS SIGNED) = CAST(r.taskid AS SIGNED)
                ) AS ReopenRequestCount
            FROM taskreopenrequest r
            INNER JOIN tasks t
                ON BINARY t.projectid = BINARY r.projectcode
               AND CAST(t.id AS SIGNED) = CAST(r.taskid AS SIGNED)
            LEFT JOIN taskexecutionstate s
                ON BINARY s.projectcode = BINARY r.projectcode
               AND CAST(s.taskid AS SIGNED) = CAST(r.taskid AS SIGNED)
            LEFT JOIN workflowroles wr
                ON BINARY wr.rolecode = BINARY r.currentrolecode
            LEFT JOIN users requester
                ON BINARY requester.userid = BINARY r.requestedbyuserid
               AND requester.appcode = @AppCode
               AND
               (
                    requester.databasecode = @DatabaseCode
                    OR requester.databasecode IS NULL
                    OR requester.databasecode = ''
               )
            WHERE BINARY r.requestno = BINARY @RequestNo
              AND EXISTS
              (
                  SELECT 1
                  FROM workflowtrail access_trail
                  WHERE BINARY access_trail.reqno = BINARY r.requestno
                    AND BINARY COALESCE(access_trail.resourceid, '') =
                        BINARY @ActionedByUserId
                    AND COALESCE(access_trail.action, '') IN ('1', '2', '3')
                    AND
                    (
                        access_trail.appcode = @AppCode
                        OR access_trail.appcode IS NULL
                        OR access_trail.appcode = ''
                    )
              )
            ORDER BY requester.id DESC
            LIMIT 1;
            """;

        return _db.QueryFirstOrDefaultAsync<TaskReopenApprovalSnapshot>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ActionedByUserId = actionedByUserId.Trim(),
                AppCode = appCode.Trim(),
                DatabaseCode = databaseCode.Trim()
            },
            cancellationToken: cancellationToken);
    }

    public async Task<IReadOnlyList<TaskReopenRoleDirectoryItem>> GetRoleDirectoryAsync(
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken = default)
    {
        var normalizedRoleCodes = NormalizeRoleCodes(roleCodes);
        if (normalizedRoleCodes.Length == 0)
            return Array.Empty<TaskReopenRoleDirectoryItem>();

        const string sql = """
            SELECT DISTINCT
                rolecode AS RoleCode,
                COALESCE(NULLIF(TRIM(roledsc), ''), rolecode) AS RoleName
            FROM workflowroles
            WHERE rolecode IN @RoleCodes
            ORDER BY autonumber;
            """;

        var rows = await _db.QueryAsync<TaskReopenRoleDirectoryItem>(
            sql,
            new { RoleCodes = normalizedRoleCodes },
            cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<IReadOnlyList<TaskReopenWorkflowTrailItem>> GetWorkflowTrailAsync(
        string requestNo,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNo);
        ArgumentException.ThrowIfNullOrWhiteSpace(appCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        const string sql = """
            SELECT
                wt.autonumber AS AutoNumber,
                COALESCE(wt.reqno, '') AS RequestNo,
                COALESCE(wt.workflowcode, '') AS WorkflowCode,
                COALESCE(wt.action, '') AS ActionCode,
                COALESCE(wt.comment, '') AS Comment,
                wt.actiontime AS ActionAtUtc,
                CAST(COALESCE(NULLIF(TRIM(wt.level), ''), '0') AS SIGNED) AS Level,
                CASE
                    WHEN COALESCE(wt.action, '') = '0' THEN ''
                    ELSE COALESCE(wt.rolename, '')
                END AS WorkflowRoleCode,
                CASE
                    WHEN COALESCE(wt.action, '') = '0' THEN 'Request Submitted'
                    ELSE COALESCE(
                        NULLIF(TRIM(wr.roledsc), ''),
                        NULLIF(TRIM(wt.rolename), ''),
                        'Workflow Role'
                    )
                END AS WorkflowRoleName,
                COALESCE(wt.resourceid, '') AS ActionedByUserId,
                COALESCE(
                    NULLIF(TRIM(actor.fullname), ''),
                    NULLIF(TRIM(actor.username), ''),
                    NULLIF(TRIM(wt.resourceid), ''),
                    'System'
                ) AS ActionedByName
            FROM workflowtrail wt
            LEFT JOIN workflowroles wr
                ON wr.rolecode = wt.rolename
            LEFT JOIN users actor
                ON actor.id =
                (
                    SELECT MAX(actor_match.id)
                    FROM users actor_match
                    WHERE actor_match.userid = wt.resourceid
                      AND actor_match.appcode = @AppCode
                      AND (
                            actor_match.databasecode = @DatabaseCode
                            OR actor_match.databasecode IS NULL
                            OR actor_match.databasecode = ''
                          )
                )
            WHERE wt.reqno = @RequestNo
              AND (
                    wt.appcode = @AppCode
                    OR wt.appcode IS NULL
                    OR wt.appcode = ''
                  )
            ORDER BY wt.actiontime, wt.autonumber;
            """;

        var rows = await _db.QueryAsync<TaskReopenWorkflowTrailItem>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                AppCode = appCode.Trim(),
                DatabaseCode = databaseCode.Trim()
            },
            cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<IReadOnlyList<TaskReopenApproverMemberItem>> GetApproverMembersAsync(
        IReadOnlyCollection<string> roleCodes,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        var normalizedRoleCodes = NormalizeRoleCodes(roleCodes);
        if (normalizedRoleCodes.Length == 0)
            return Array.Empty<TaskReopenApproverMemberItem>();

        ArgumentException.ThrowIfNullOrWhiteSpace(appCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        const string sql = """
            SELECT DISTINCT
                u.userid AS UserId,
                COALESCE(
                    NULLIF(TRIM(u.fullname), ''),
                    NULLIF(TRIM(u.username), ''),
                    u.userid
                ) AS FullName,
                COALESCE(u.email, '') AS Email,
                COALESCE(u.usertype, '') AS UserType,
                COALESCE(u.workflowrolecode, '') AS RoleCode,
                COALESCE(
                    NULLIF(TRIM(wr.roledsc), ''),
                    u.workflowrolecode
                ) AS RoleName
            FROM users u
            LEFT JOIN workflowroles wr
                ON wr.rolecode = u.workflowrolecode
            WHERE u.workflowrolecode IN @RoleCodes
              AND u.appcode = @AppCode
              AND COALESCE(u.isactive, 1) = 1
              AND (
                    u.databasecode = @DatabaseCode
                    OR u.databasecode IS NULL
                    OR u.databasecode = ''
                  )
            ORDER BY RoleName, FullName, u.userid;
            """;

        var rows = await _db.QueryAsync<TaskReopenApproverMemberItem>(
            sql,
            new
            {
                RoleCodes = normalizedRoleCodes,
                AppCode = appCode.Trim(),
                DatabaseCode = databaseCode.Trim()
            },
            cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<IReadOnlyList<TaskReopenAssignedResourceItem>> GetAssignedResourcesAsync(
        string projectCode,
        int taskId,
        CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(
                projectCode,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var numericProjectCode) ||
            numericProjectCode <= 0 ||
            taskId <= 0)
        {
            return Array.Empty<TaskReopenAssignedResourceItem>();
        }

        const string sql = """
            SELECT
                a.resourceid AS ResourceId,
                COALESCE(
                    NULLIF(TRIM(r.resourcename), ''),
                    CONCAT('Resource ', a.resourceid)
                ) AS ResourceName,
                COALESCE(NULLIF(TRIM(r.role), ''), 'Assigned Resource') AS ResourceRole,
                CAST(COALESCE(a.unit, 0) AS DECIMAL(18,4)) AS Unit,
                COALESCE(NULLIF(TRIM(a.allocationstatus), ''), 'Active') AS AllocationStatus
            FROM assignments a
            LEFT JOIN resources r
             ON r.resourceid = a.resourceid
            AND CAST(NULLIF(TRIM(r.projectcode), '') AS SIGNED) = a.ProjectCode
            WHERE a.ProjectCode = @ProjectCode
              AND a.TaskId = @TaskId
              AND COALESCE(a.isactive, 1) = 1
              AND LOWER(COALESCE(a.allocationstatus, 'Active')) = 'active'
              AND COALESCE(a.Unit, 0) > 0
            ORDER BY ResourceName, a.resourceid;
            """;

        var rows = await _db.QueryAsync<TaskReopenAssignedResourceItem>(
            sql,
            new
            {
                ProjectCode = numericProjectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<IReadOnlyList<TaskReopenExecutionAuditItem>> GetExecutionAuditAsync(
        string projectCode,
        int taskId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        if (taskId <= 0)
            return Array.Empty<TaskReopenExecutionAuditItem>();

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                COALESCE(eventid, '') AS EventId,
                COALESCE(commandid, '') AS CommandId,
                commandcode AS CommandCode,
                COALESCE(previousstate, '') AS PreviousState,
                COALESCE(newstate, '') AS NewState,
                previousprogress AS PreviousProgress,
                newprogress AS NewProgress,
                previousversion AS PreviousVersion,
                newversion AS NewVersion,
                performedbyuserid AS PerformedByUserId,
                performedatutc AS PerformedAtUtc,
                COALESCE(comment, '') AS Comment
            FROM taskexecutionhistory
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
            ORDER BY autonumber DESC
            LIMIT 100;
            """;

        var rows = await _db.QueryAsync<TaskReopenExecutionAuditItem>(
            sql,
            new
            {
                ProjectCode = projectCode.Trim(),
                TaskId = taskId.ToString(CultureInfo.InvariantCulture)
            },
            cancellationToken: cancellationToken);

        return rows
            .Select(NormalizeAuditUtc)
            .ToArray();
    }

    private static string[] NormalizeRoleCodes(
        IReadOnlyCollection<string> roleCodes)
    {
        return roleCodes
            .Where(roleCode => !string.IsNullOrWhiteSpace(roleCode))
            .Select(roleCode => roleCode.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    private static TaskReopenExecutionAuditItem NormalizeAuditUtc(
        TaskReopenExecutionAuditItem item)
    {
        return item with
        {
            PerformedAtUtc = EnsureUtc(item.PerformedAtUtc)
        };
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
