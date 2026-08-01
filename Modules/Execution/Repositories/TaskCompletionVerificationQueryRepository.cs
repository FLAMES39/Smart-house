using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Workflow.Interface;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Repositories;

/// <summary>
/// Provides the current role-owned completion queue and the immutable history
/// of completion requests previously actioned by the authenticated user's
/// current workflow role.
/// </summary>
public sealed class TaskCompletionVerificationQueryRepository
    : ITaskCompletionVerificationQueryRepository
{
    private const string QueueProjection = """
        SELECT
            h.commandid AS SubmissionCommandId,
            r.projectcode AS ProjectCode,
            CAST(r.taskid AS SIGNED) AS TaskId,
            COALESCE(
                NULLIF(TRIM(t.name), ''),
                CONCAT('Task ', r.taskid)) AS TaskName,
            COALESCE(
                NULLIF(TRIM(t.priority), ''),
                'Normal') AS Priority,
            STR_TO_DATE(
                NULLIF(TRIM(t.startdate), ''),
                '%Y-%m-%d') AS StartDate,
            STR_TO_DATE(
                NULLIF(TRIM(t.enddate), ''),
                '%Y-%m-%d') AS EndDate,
            CAST(r.submittedprogress AS DECIMAL(18,4)) AS Progress,
            CAST(r.submittedwork AS DECIMAL(18,4)) AS Work,
            r.submittedversion AS ExecutionVersion,
            r.requestedbyuserid AS SubmittedByUserId,
            r.requestedatutc AS SubmittedAtUtc,
            COALESCE(
                NULLIF(TRIM(r.submissioncomment), ''),
                NULLIF(TRIM(h.comment), ''),
                '') AS SubmissionComment,
            COALESCE(t.notes, '') AS ProgressNotes,
            (
                SELECT COUNT(DISTINCT a.resourceid)
                FROM assignments a
                WHERE a.projectcode =
                    CAST(r.projectcode AS SIGNED)
                  AND a.taskid =
                    CAST(r.taskid AS SIGNED)
                  AND COALESCE(a.isactive, 1) = 1
                  AND LOWER(
                      COALESCE(
                          a.allocationstatus,
                          'active')) = 'active'
                  AND COALESCE(a.unit, 0) > 0
            ) AS AssignedResourceCount,
            (
                SELECT CAST(
                    COALESCE(SUM(a.unit), 0)
                    AS DECIMAL(18,4))
                FROM assignments a
                WHERE a.projectcode =
                    CAST(r.projectcode AS SIGNED)
                  AND a.taskid =
                    CAST(r.taskid AS SIGNED)
                  AND COALESCE(a.isactive, 1) = 1
                  AND LOWER(
                      COALESCE(
                          a.allocationstatus,
                          'active')) = 'active'
                  AND COALESCE(a.unit, 0) > 0
            ) AS AssignedUnits,
            CASE
                WHEN NULLIF(
                    TRIM(t.predecessor),
                    '') IS NULL
                    THEN 0
                ELSE 1 +
                    LENGTH(t.predecessor) -
                    LENGTH(
                        REPLACE(
                            t.predecessor,
                            ',',
                            ''))
            END AS DependencyCount
        FROM taskcompletionapprovalrequest r
        INNER JOIN taskexecutionhistory h
            ON BINARY h.commandid =
               BINARY r.submissioncommandid
           AND BINARY h.commandcode =
               BINARY 'SubmitTaskForVerification'
           AND h.newversion =
               r.submittedversion
        LEFT JOIN tasks t
            ON BINARY t.projectid =
               BINARY r.projectcode
           AND BINARY t.id =
               BINARY r.taskid
        """;

    private readonly IDapperExecutor _db;
    private readonly IWorkflowService _workflowService;

    public TaskCompletionVerificationQueryRepository(
        IDapperExecutor db,
        IWorkflowService workflowService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
    }

    public async Task<IReadOnlyList<
        TaskCompletionVerificationQueueItem>> GetPendingAsync(
            string? projectCode,
            CancellationToken cancellationToken = default)
    {
        var roleCode = await ResolveCurrentRoleAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<TaskCompletionVerificationQueueItem>();

        var sql = QueueProjection + """

            WHERE BINARY r.requeststatus =
                  BINARY 'Pending'
              AND BINARY r.currentrolecode =
                  BINARY @CurrentRoleCode
              AND EXISTS
              (
                  SELECT 1
                  FROM pendingapproval pa
                  WHERE BINARY pa.refno =
                        BINARY r.requestno
                    AND BINARY pa.module =
                        BINARY @Module
                    AND BINARY pa.submodule =
                        BINARY @SubModule
                    AND BINARY pa.rolecode =
                        BINARY r.currentrolecode
              )
              AND EXISTS
              (
                  SELECT 1
                  FROM taskexecutionstate state
                  WHERE BINARY state.projectcode =
                        BINARY r.projectcode
                    AND BINARY state.taskid =
                        BINARY r.taskid
                    AND state.version =
                        r.submittedversion
                    AND BINARY state.executionstate =
                        BINARY 'Verifying'
                    AND BINARY COALESCE(
                        state.verificationstatus,
                        'Pending') =
                        BINARY 'Pending'
              )
            """;

        object parameters;

        if (string.IsNullOrWhiteSpace(projectCode))
        {
            parameters = new
            {
                Module = TaskCompletionWorkflowCodes.Module,
                SubModule = TaskCompletionWorkflowCodes.SubModule,
                CurrentRoleCode = roleCode
            };
        }
        else
        {
            sql += """

              AND BINARY r.projectcode =
                  BINARY @ProjectCode
            """;

            parameters = new
            {
                Module = TaskCompletionWorkflowCodes.Module,
                SubModule = TaskCompletionWorkflowCodes.SubModule,
                CurrentRoleCode = roleCode,
                ProjectCode = projectCode.Trim()
            };
        }

        sql += """

            ORDER BY
                r.requestedatutc,
                r.projectcode,
                CAST(r.taskid AS SIGNED);
            """;

        var rows = await _db.QueryAsync<
            TaskCompletionVerificationQueueItem>(
                sql,
                parameters,
                cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<IReadOnlyList<
        TaskCompletionVerificationQueueItem>> GetRoleHistoryAsync(
            string? projectCode,
            CancellationToken cancellationToken = default)
    {
        var roleCode = await ResolveCurrentRoleAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<TaskCompletionVerificationQueueItem>();

        var sql = QueueProjection + """

            WHERE EXISTS
            (
                SELECT 1
                FROM workflowtrail participation
                WHERE BINARY participation.reqno =
                      BINARY r.requestno
                  AND BINARY TRIM(
                      COALESCE(
                          participation.rolecode,
                          '')) =
                      BINARY @CurrentRoleCode
                  AND BINARY COALESCE(
                      participation.action,
                      '') IN (
                          BINARY '1',
                          BINARY '2')
            )
            """;

        object parameters;

        if (string.IsNullOrWhiteSpace(projectCode))
        {
            parameters = new
            {
                CurrentRoleCode = roleCode
            };
        }
        else
        {
            sql += """

              AND BINARY r.projectcode =
                  BINARY @ProjectCode
            """;

            parameters = new
            {
                CurrentRoleCode = roleCode,
                ProjectCode = projectCode.Trim()
            };
        }

        sql += """

            ORDER BY
                COALESCE(
                    r.finaldecisionatutc,
                    r.lastdecisionatutc,
                    r.requestedatutc) DESC,
                r.requestedatutc DESC,
                r.projectcode,
                CAST(r.taskid AS SIGNED);
            """;

        var rows = await _db.QueryAsync<
            TaskCompletionVerificationQueueItem>(
                sql,
                parameters,
                cancellationToken: cancellationToken);

        return rows.ToArray();
    }

    public async Task<TaskCompletionVerificationDetails?> GetDetailsAsync(
        Guid submissionCommandId,
        string? projectCode,
        CancellationToken cancellationToken = default)
    {
        var roleCode = await ResolveCurrentRoleAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return null;

        var sql = QueueProjection + """

            WHERE BINARY r.submissioncommandid =
                  BINARY @SubmissionCommandId
              AND BINARY r.requeststatus =
                  BINARY 'Pending'
              AND BINARY r.currentrolecode =
                  BINARY @CurrentRoleCode
              AND EXISTS
              (
                  SELECT 1
                  FROM pendingapproval pa
                  WHERE BINARY pa.refno =
                        BINARY r.requestno
                    AND BINARY pa.module =
                        BINARY @Module
                    AND BINARY pa.submodule =
                        BINARY @SubModule
                    AND BINARY pa.rolecode =
                        BINARY r.currentrolecode
              )
              AND EXISTS
              (
                  SELECT 1
                  FROM taskexecutionstate state
                  WHERE BINARY state.projectcode =
                        BINARY r.projectcode
                    AND BINARY state.taskid =
                        BINARY r.taskid
                    AND state.version =
                        r.submittedversion
                    AND BINARY state.executionstate =
                        BINARY 'Verifying'
                    AND BINARY COALESCE(
                        state.verificationstatus,
                        'Pending') =
                        BINARY 'Pending'
              )
              AND
              (
                  @ProjectCode IS NULL
                  OR BINARY r.projectcode =
                     BINARY @ProjectCode
              )
            LIMIT 1;
            """;

        var item = await _db.QueryFirstOrDefaultAsync<
            TaskCompletionVerificationQueueItem>(
                sql,
                new
                {
                    SubmissionCommandId =
                        submissionCommandId.ToString("D"),
                    Module = TaskCompletionWorkflowCodes.Module,
                    SubModule = TaskCompletionWorkflowCodes.SubModule,
                    CurrentRoleCode = roleCode,
                    ProjectCode = NormalizeOptional(projectCode)
                },
                cancellationToken: cancellationToken);

        return await LoadDetailsAsync(item, cancellationToken);
    }

    public async Task<TaskCompletionVerificationDetails?>
        GetRoleHistoryDetailsAsync(
            Guid submissionCommandId,
            string? projectCode,
            CancellationToken cancellationToken = default)
    {
        var roleCode = await ResolveCurrentRoleAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return null;

        var sql = QueueProjection + """

            WHERE BINARY r.submissioncommandid =
                  BINARY @SubmissionCommandId
              AND EXISTS
              (
                  SELECT 1
                  FROM workflowtrail participation
                  WHERE BINARY participation.reqno =
                        BINARY r.requestno
                    AND BINARY TRIM(
                        COALESCE(
                            participation.rolecode,
                            '')) =
                        BINARY @CurrentRoleCode
                    AND BINARY COALESCE(
                        participation.action,
                        '') IN (
                            BINARY '1',
                            BINARY '2')
              )
              AND
              (
                  @ProjectCode IS NULL
                  OR BINARY r.projectcode =
                     BINARY @ProjectCode
              )
            LIMIT 1;
            """;

        var item = await _db.QueryFirstOrDefaultAsync<
            TaskCompletionVerificationQueueItem>(
                sql,
                new
                {
                    SubmissionCommandId =
                        submissionCommandId.ToString("D"),
                    CurrentRoleCode = roleCode,
                    ProjectCode = NormalizeOptional(projectCode)
                },
                cancellationToken: cancellationToken);

        return await LoadDetailsAsync(item, cancellationToken);
    }

    public async Task<TaskCompletionVerificationGovernance?>
        GetGovernanceAsync(
            Guid submissionCommandId,
            string? projectCode,
            CancellationToken cancellationToken = default)
    {
        var roleCode = await ResolveCurrentRoleAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return null;

        const string requestSql = """
            SELECT
                r.requestno AS RequestNo,
                r.submissioncommandid AS SubmissionCommandId,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                r.workflowcode AS WorkflowCode,
                COALESCE(r.currentrolecode, '') AS CurrentRoleCode,
                COALESCE(
                    NULLIF(TRIM(workflowRole.roledsc), ''),
                    NULLIF(TRIM(r.currentrolecode), ''),
                    'Closed') AS CurrentRoleName,
                r.requeststatus AS RequestStatus,
                r.approvallevel AS ApprovalLevel,
                r.requestedbyuserid AS RequestedByUserId,
                r.requestedatutc AS RequestedAtUtc,
                COALESCE(
                    r.lastdecisionbyuserid,
                    '') AS LastDecisionByUserId,
                COALESCE(
                    r.lastdecisionrolecode,
                    '') AS LastDecisionRoleCode,
                COALESCE(
                    r.lastdecisioncomment,
                    '') AS LastDecisionComment,
                r.lastdecisionatutc AS LastDecisionAtUtc,
                COALESCE(
                    r.finaldecisionbyuserid,
                    '') AS FinalDecisionByUserId,
                COALESCE(
                    r.finaldecisioncomment,
                    '') AS FinalDecisionComment,
                r.finaldecisionatutc AS FinalDecisionAtUtc
            FROM taskcompletionapprovalrequest r
            LEFT JOIN workflowroles workflowRole
                ON BINARY workflowRole.rolecode =
                   BINARY r.currentrolecode
            WHERE BINARY r.submissioncommandid =
                  BINARY @SubmissionCommandId
              AND
              (
                  @ProjectCode IS NULL
                  OR BINARY r.projectcode =
                     BINARY @ProjectCode
              )
              AND
              (
                  EXISTS
                  (
                      SELECT 1
                      FROM pendingapproval pa
                      WHERE BINARY pa.refno =
                            BINARY r.requestno
                        AND BINARY pa.module =
                            BINARY @Module
                        AND BINARY pa.submodule =
                            BINARY @SubModule
                        AND @CurrentRoleCode IS NOT NULL
                        AND BINARY pa.rolecode =
                            BINARY @CurrentRoleCode
                        AND BINARY r.currentrolecode =
                            BINARY @CurrentRoleCode
                  )
                  OR EXISTS
                  (
                      SELECT 1
                      FROM workflowtrail participation
                      WHERE BINARY participation.reqno =
                            BINARY r.requestno
                        AND BINARY TRIM(
                            COALESCE(
                                participation.rolecode,
                                '')) =
                            BINARY @CurrentRoleCode
                        AND BINARY COALESCE(
                            participation.action,
                            '') IN (
                                BINARY '1',
                                BINARY '2')
                  )
              )
            LIMIT 1;
            """;

        var governance = await _db.QueryFirstOrDefaultAsync<
            TaskCompletionVerificationGovernance>(
                requestSql,
                new
                {
                    SubmissionCommandId =
                        submissionCommandId.ToString("D"),
                    CurrentRoleCode = roleCode,
                    ProjectCode = NormalizeOptional(projectCode),
                    Module = TaskCompletionWorkflowCodes.Module,
                    SubModule = TaskCompletionWorkflowCodes.SubModule
                },
                cancellationToken: cancellationToken);

        if (governance is null)
            return null;

        const string decisionsSql = """
            SELECT
                trail.autonumber AS AutoNumber,
                COALESCE(trail.action, '') AS ActionCode,
                COALESCE(
                    trail.resourceid,
                    '') AS ActionedByUserId,
                COALESCE(trail.rolecode, '') AS RoleCode,
                COALESCE(trail.rolename, '') AS RoleName,
                CAST(
                    COALESCE(trail.level, '0')
                    AS SIGNED) AS ApprovalLevel,
                COALESCE(trail.comment, '') AS Comment,
                trail.actiontime AS ActionedAtUtc
            FROM workflowtrail trail
            WHERE BINARY trail.reqno =
                  BINARY @RequestNo
            ORDER BY
                trail.autonumber,
                trail.actiontime;
            """;

        var decisions = await _db.QueryAsync<
            TaskCompletionVerificationWorkflowDecision>(
                decisionsSql,
                new
                {
                    governance.RequestNo
                },
                cancellationToken: cancellationToken);

        return governance with
        {
            Decisions = decisions.ToArray()
        };
    }

    private async Task<TaskCompletionVerificationDetails?> LoadDetailsAsync(
        TaskCompletionVerificationQueueItem? item,
        CancellationToken cancellationToken)
    {
        if (item is null)
            return null;

        const string assignmentSql = """
            SELECT
                a.resourceid AS ResourceId,
                COALESCE(
                    (
                        SELECT NULLIF(
                            TRIM(resource.resourcename),
                            '')
                        FROM resources resource
                        WHERE resource.resourceid =
                              a.resourceid
                          AND
                          (
                              NULLIF(
                                  TRIM(resource.projectcode),
                                  '') IS NULL
                              OR CAST(
                                  resource.projectcode
                                  AS SIGNED) =
                                  a.projectcode
                          )
                        ORDER BY
                            CASE
                                WHEN CAST(
                                    COALESCE(
                                        NULLIF(
                                            TRIM(
                                                resource.projectcode),
                                            ''),
                                        '-1')
                                    AS SIGNED) =
                                    a.projectcode
                                    THEN 0
                                ELSE 1
                            END,
                            resource.autonumber DESC
                        LIMIT 1
                    ),
                    CONCAT(
                        'Resource ',
                        a.resourceid)) AS ResourceName,
                CAST(
                    COALESCE(a.unit, 0)
                    AS DECIMAL(18,4)) AS Unit,
                COALESCE(
                    a.allocationstatus,
                    'Active') AS AllocationStatus
            FROM assignments a
            WHERE a.projectcode =
                  @ProjectCodeNumeric
              AND a.taskid =
                  @TaskId
              AND COALESCE(a.isactive, 1) = 1
              AND LOWER(
                  COALESCE(
                      a.allocationstatus,
                      'active')) = 'active'
              AND COALESCE(a.unit, 0) > 0
            ORDER BY
                ResourceName,
                a.resourceid;
            """;

        var assignments = await _db.QueryAsync<
            CompletionVerificationAssignmentItem>(
                assignmentSql,
                new
                {
                    ProjectCodeNumeric = int.TryParse(
                        item.ProjectCode,
                        NumberStyles.Integer,
                        CultureInfo.InvariantCulture,
                        out var numericProjectCode)
                            ? numericProjectCode
                            : -1,
                    item.TaskId
                },
                cancellationToken: cancellationToken);

        const string auditSql = """
            SELECT
                autonumber AS AutoNumber,
                commandcode AS CommandCode,
                previousstate AS PreviousState,
                newstate AS NewState,
                previousprogress AS PreviousProgress,
                newprogress AS NewProgress,
                previousversion AS PreviousVersion,
                newversion AS NewVersion,
                performedbyuserid AS PerformedByUserId,
                performedatutc AS PerformedAtUtc,
                COALESCE(comment, '') AS Comment
            FROM taskexecutionhistory
            WHERE BINARY projectcode =
                  BINARY @ProjectCode
              AND BINARY taskid =
                  BINARY @TaskId
            ORDER BY autonumber DESC
            LIMIT 50;
            """;

        var audit = await _db.QueryAsync<
            CompletionVerificationAuditItem>(
                auditSql,
                new
                {
                    item.ProjectCode,
                    TaskId = item.TaskId.ToString(
                        CultureInfo.InvariantCulture)
                },
                cancellationToken: cancellationToken);

        return new TaskCompletionVerificationDetails
        {
            Submission = item,
            Assignments = assignments.ToList(),
            AuditTrail = audit.ToList()
        };
    }

    private async Task<string?> ResolveCurrentRoleAsync()
    {
        try
        {
            var roleCode = await _workflowService
                .GetCurrentUserWorkflowRoleCodeAsync();

            return NormalizeOptional(roleCode);
        }
        catch
        {
            return null;
        }
    }

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
}
