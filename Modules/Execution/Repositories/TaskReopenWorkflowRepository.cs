using Dapper;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Database.Interface;
using System.Data;
using System.Text;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskReopenWorkflowRepository : ITaskReopenWorkflowRepository
{
    private const string Module = "taskexecution";
    private const string SubModule = "TaskReopen";

    private readonly IDapperExecutor _db;

    public TaskReopenWorkflowRepository(IDapperExecutor db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task<bool> TryInsertRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskReopenWorkflowRuntime request,
        string activeKey,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT IGNORE INTO taskreopenrequest
            (
                requestno,
                activekey,
                projectcode,
                taskid,
                workflowcode,
                currentrolecode,
                requeststatus,
                submittedversion,
                previousprogress,
                targetprogress,
                reasoncode,
                reason,
                impactstatement,
                requestedbyuserid,
                requestedatutc,
                approvallevel,
                rowversion
            )
            VALUES
            (
                @RequestNo,
                @ActiveKey,
                @ProjectCode,
                @TaskId,
                @WorkflowCode,
                @CurrentRoleCode,
                'Pending',
                @SubmittedVersion,
                @PreviousProgress,
                @TargetProgress,
                @ReasonCode,
                @Reason,
                @ImpactStatement,
                @RequestedByUserId,
                @RequestedAtUtc,
                0,
                1
            );
            """;

        var affected = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    request.RequestNo,
                    ActiveKey = activeKey,
                    request.ProjectCode,
                    TaskId = request.TaskId.ToString(),
                    request.WorkflowCode,
                    request.CurrentRoleCode,
                    request.SubmittedVersion,
                    request.PreviousProgress,
                    request.TargetProgress,
                    request.ReasonCode,
                    request.Reason,
                    request.ImpactStatement,
                    request.RequestedByUserId,
                    request.RequestedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));

        return affected == 1;
    }

    public Task<TaskReopenWorkflowRuntime?> GetRequestForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                r.requestno AS RequestNo,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                r.requeststatus AS RequestStatus,
                r.submittedversion AS SubmittedVersion,
                r.previousprogress AS PreviousProgress,
                r.targetprogress AS TargetProgress,
                r.reasoncode AS ReasonCode,
                r.reason AS Reason,
                r.impactstatement AS ImpactStatement,
                r.requestedbyuserid AS RequestedByUserId,
                r.requestedatutc AS RequestedAtUtc,
                r.approvallevel AS ApprovalLevel,
                r.rowversion AS RowVersion,
                COALESCE(pa.resourceid, '') AS ResourceContactId,
                COALESCE(pa.rolecode, '') AS PendingRoleCode,
                COALESCE(pa.workflowcode, '') AS PendingWorkflowCode,
                COALESCE(pa.sendercode, '') AS PendingSenderCode
            FROM taskreopenrequest r
            LEFT JOIN pendingapproval pa
                ON pa.refno = r.requestno
               AND pa.module = @Module
               AND pa.submodule = @SubModule
            WHERE r.requestno = @RequestNo
            ORDER BY pa.timestamp DESC, pa.autonumber DESC
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<TaskReopenWorkflowRuntime>(
            new CommandDefinition(
                sql,
                new
                {
                    RequestNo = requestNo,
                    Module,
                    SubModule
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> HasPendingRequestForTaskAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM taskreopenrequest
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND requeststatus = 'Pending';
            """;

        var count = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = taskId.ToString()
                },
                transaction,
                cancellationToken: cancellationToken));

        return count > 0;
    }

    public Task InsertPendingApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string roleCode,
        string workflowCode,
        string senderCode,
        string resourceContactId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO pendingapproval
            (
                module,
                refno,
                rolecode,
                workflowcode,
                timestamp,
                refcode,
                sendercode,
                resourceid,
                submodule
            )
            VALUES
            (
                @Module,
                @RequestNo,
                @RoleCode,
                @WorkflowCode,
                UTC_TIMESTAMP(6),
                @RefCode,
                @SenderCode,
                @ResourceContactId,
                @SubModule
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    Module,
                    RequestNo = requestNo,
                    RoleCode = roleCode,
                    WorkflowCode = workflowCode,
                    RefCode = requestNo,
                    SenderCode = senderCode,
                    ResourceContactId = resourceContactId.Trim(),
                    SubModule
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task MovePendingApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string currentRoleCode,
        string? nextRoleCode,
        string workflowCode,
        string senderCode,
        string resourceContactId,
        CancellationToken cancellationToken)
    {
        const string deleteSql = """
            DELETE FROM pendingapproval
            WHERE module = @Module
              AND submodule = @SubModule
              AND refno = @RequestNo
              AND rolecode = @CurrentRoleCode;
            """;

        var deleted = await connection.ExecuteAsync(
            new CommandDefinition(
                deleteSql,
                new
                {
                    Module,
                    SubModule,
                    RequestNo = requestNo,
                    CurrentRoleCode = currentRoleCode
                },
                transaction,
                cancellationToken: cancellationToken));

        if (deleted != 1)
        {
            throw new InvalidOperationException(
                "The current pending approval row could not be moved.");
        }

        if (string.IsNullOrWhiteSpace(nextRoleCode))
            return;

        await InsertPendingApprovalAsync(
            connection,
            transaction,
            requestNo,
            nextRoleCode,
            workflowCode,
            senderCode,
            resourceContactId,
            cancellationToken);
    }

    public Task InsertWorkflowTrailAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string resourceContactId,
        string workflowCode,
        string appCode,
        string action,
        int level,
        string roleName,
        string rolecode,
        string comment,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO workflowtrail
            (
                reqno,
                resourceid,
                workflowcode,
                appcode,
                action,
                comment,
                actiontime,
                level,
                rolename,
                rolecode
            )
            VALUES
            (
                @RequestNo,
                @ResourceContactId,
                @WorkflowCode,
                @AppCode,
                @Action,
                @Comment,
                UTC_TIMESTAMP(6),
                @Level,
                @RoleName,
                @rolecode
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    RequestNo = requestNo,
                    ResourceContactId = resourceContactId.Trim(),
                    WorkflowCode = workflowCode,
                    AppCode = appCode,
                    Action = action,
                    Comment = comment,
                    Level = level,
                    RoleName = roleName,
                    rolecode = rolecode
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<int> AdvanceRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        long expectedRowVersion,
        string nextRoleCode,
        int approvalLevel,
        string userId,
        string roleCode,
        string comment,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskreopenrequest
            SET
                currentrolecode = @NextRoleCode,
                lastdecisionbyuserid = @UserId,
                lastdecisionrolecode = @RoleCode,
                lastdecisioncomment = @Comment,
                lastdecisionatutc = @OccurredAtUtc,
                approvallevel = @ApprovalLevel,
                rowversion = rowversion + 1
            WHERE requestno = @RequestNo
              AND requeststatus = 'Pending'
              AND rowversion = @ExpectedRowVersion;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    RequestNo = requestNo,
                    ExpectedRowVersion = expectedRowVersion,
                    NextRoleCode = nextRoleCode,
                    ApprovalLevel = approvalLevel,
                    UserId = userId,
                    RoleCode = roleCode,
                    Comment = comment,
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<int> FinalizeRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        long expectedRowVersion,
        string status,
        int approvalLevel,
        string userId,
        string roleCode,
        string comment,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskreopenrequest
            SET
                activekey = NULL,
                requeststatus = @Status,
                currentrolecode = '',
                lastdecisionbyuserid = @UserId,
                lastdecisionrolecode = @RoleCode,
                lastdecisioncomment = @Comment,
                lastdecisionatutc = @OccurredAtUtc,
                finaldecisionbyuserid = @UserId,
                finaldecisioncomment = @Comment,
                finaldecisionatutc = @OccurredAtUtc,
                approvallevel = @ApprovalLevel,
                rowversion = rowversion + 1
            WHERE requestno = @RequestNo
              AND requeststatus = 'Pending'
              AND rowversion = @ExpectedRowVersion;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    RequestNo = requestNo,
                    ExpectedRowVersion = expectedRowVersion,
                    Status = status,
                    ApprovalLevel = approvalLevel,
                    UserId = userId,
                    RoleCode = roleCode,
                    Comment = comment,
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<IReadOnlyList<TaskReopenRequestRow>> QueryAsync(
        string? currentRoleCode,
        string? requestedByUserId,
        CancellationToken cancellationToken) =>
        QueryInternalAsync(
            currentRoleCode,
            requestedByUserId,
            actionedByUserId: null,
            appCode: null,
            cancellationToken);

    public Task<IReadOnlyList<TaskReopenRequestRow>> QueryActionedByUserAsync(
        string userId,
        string appCode,
        CancellationToken cancellationToken)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(appCode);

        return QueryInternalAsync(
            currentRoleCode: null,
            requestedByUserId: null,
            actionedByUserId: userId.Trim(),
            appCode: appCode.Trim(),
            cancellationToken);
    }

    private async Task<IReadOnlyList<TaskReopenRequestRow>> QueryInternalAsync(
        string? currentRoleCode,
        string? requestedByUserId,
        string? actionedByUserId,
        string? appCode,
        CancellationToken cancellationToken)
    {
        var sql = new StringBuilder(
            """
            SELECT
                r.requestno AS RequestNo,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', r.taskid)) AS TaskName,
                r.requeststatus AS RequestStatus,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                r.submittedversion AS SubmittedVersion,
                r.previousprogress AS PreviousProgress,
                r.targetprogress AS TargetProgress,
                r.reasoncode AS ReasonCode,
                r.reason AS Reason,
                r.impactstatement AS ImpactStatement,
                r.requestedbyuserid AS RequestedByUserId,
                r.requestedatutc AS RequestedAtUtc,
                r.approvallevel AS ApprovalLevel,
                COALESCE(NULLIF(TRIM(t.status), ''), 'Completed') AS PreviousStatus,
                COALESCE(
                    (
                        SELECT MAX(h.performedatutc)
                        FROM taskexecutionhistory h
                        WHERE BINARY h.projectcode = BINARY r.projectcode
                          AND CAST(h.taskid AS SIGNED) = CAST(r.taskid AS SIGNED)
                          AND h.commandcode = 'VerifyTaskCompletion'
                    ),
                    STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d')
                ) AS CompletionDateUtc,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,2)) AS DurationConsumedDays,
                COALESCE(NULLIF(TRIM(t.name), ''), CONCAT('Task ', r.taskid)) AS DeliverableName,
                COALESCE(NULLIF(TRIM(es.verificationstatus), ''), 'Verified') AS PreviousVerificationStatus
            FROM taskreopenrequest r
            LEFT JOIN tasks t
                ON BINARY t.projectid = BINARY r.projectcode
               AND CAST(t.id AS SIGNED) = CAST(r.taskid AS SIGNED)
            LEFT JOIN taskexecutionstate es
                ON BINARY es.projectcode = BINARY r.projectcode
               AND CAST(es.taskid AS SIGNED) = CAST(r.taskid AS SIGNED)
            WHERE 1 = 1
            """);

        var parameters = new DynamicParameters();
        sql.AppendLine();

        if (!string.IsNullOrWhiteSpace(currentRoleCode))
        {
            sql.AppendLine("AND r.requeststatus = 'Pending'");
            sql.AppendLine("AND BINARY r.currentrolecode = BINARY @CurrentRoleCode");
            parameters.Add("CurrentRoleCode", currentRoleCode.Trim(), DbType.String);
        }

        if (!string.IsNullOrWhiteSpace(requestedByUserId))
        {
            sql.AppendLine("AND BINARY r.requestedbyuserid = BINARY @RequestedByUserId");
            parameters.Add("RequestedByUserId", requestedByUserId.Trim(), DbType.String);
        }

        if (!string.IsNullOrWhiteSpace(actionedByUserId))
        {
            sql.AppendLine(
                """
                AND EXISTS
                (
                    SELECT 1
                    FROM workflowtrail participation
                    WHERE BINARY participation.reqno = BINARY r.requestno
                      AND BINARY COALESCE(participation.resourceid, '') = BINARY @ActionedByUserId
                      AND COALESCE(participation.action, '') IN ('1', '2', '3')
                      AND
                      (
                          participation.appcode = @AppCode
                          OR participation.appcode IS NULL
                          OR participation.appcode = ''
                      )
                )
                """);

            parameters.Add("ActionedByUserId", actionedByUserId.Trim(), DbType.String);
            parameters.Add("AppCode", appCode?.Trim() ?? string.Empty, DbType.String);
        }

        sql.AppendLine("ORDER BY r.requestedatutc DESC, r.requestno DESC;");

        var rows = await _db.QueryAsync<TaskReopenRequestRow>(
            sql.ToString(),
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToArray();
    }

}