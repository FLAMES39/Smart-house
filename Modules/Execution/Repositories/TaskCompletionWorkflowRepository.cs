using Dapper;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using System.Data;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskCompletionWorkflowRepository
    : ITaskCompletionWorkflowRepository
{
    public async Task<bool> HasPendingRequestForTaskAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM taskcompletionapprovalrequest
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND requeststatus = 'Pending';
            """;

        var count = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode.Trim(),
                    TaskId = taskId.ToString(
                        CultureInfo.InvariantCulture)
                },
                transaction,
                cancellationToken: cancellationToken));

        return count > 0;
    }

    public async Task<bool> TryInsertRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskCompletionWorkflowRuntime request,
        string activeKey,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT IGNORE INTO taskcompletionapprovalrequest
            (
                requestno,
                activekey,
                projectcode,
                taskid,
                submissioncommandid,
                workflowcode,
                currentrolecode,
                requeststatus,
                submittedversion,
                previousprogress,
                submittedprogress,
                submittedwork,
                submissioncomment,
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
                @SubmissionCommandId,
                @WorkflowCode,
                @CurrentRoleCode,
                'Pending',
                @SubmittedVersion,
                @PreviousProgress,
                100,
                @SubmittedWork,
                @SubmissionComment,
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
                    ActiveKey = activeKey.Trim(),
                    request.ProjectCode,
                    TaskId = request.TaskId.ToString(
                        CultureInfo.InvariantCulture),
                    SubmissionCommandId =
                        request.SubmissionCommandId.ToString("D"),
                    request.WorkflowCode,
                    request.CurrentRoleCode,
                    request.SubmittedVersion,
                    request.PreviousProgress,
                    request.SubmittedWork,
                    SubmissionComment = EmptyToNull(
                        request.SubmissionComment),
                    request.RequestedByUserId,
                    request.RequestedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));

        return affected == 1;
    }

    public Task<TaskCompletionWorkflowRuntime?>
        GetPendingRequestForTaskForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int taskId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                r.requestno AS RequestNo,
                r.projectcode AS ProjectCode,
                CAST(r.taskid AS SIGNED) AS TaskId,
                r.submissioncommandid AS SubmissionCommandId,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                r.requeststatus AS RequestStatus,
                r.submittedversion AS SubmittedVersion,
                r.previousprogress AS PreviousProgress,
                r.submittedprogress AS SubmittedProgress,
                r.submittedwork AS SubmittedWork,
                COALESCE(r.submissioncomment, '') AS SubmissionComment,
                r.requestedbyuserid AS RequestedByUserId,
                r.requestedatutc AS RequestedAtUtc,
                r.approvallevel AS ApprovalLevel,
                r.rowversion AS RowVersion,
                COALESCE(pa.resourceid, '') AS ResourceContactId,
                COALESCE(pa.rolecode, '') AS PendingRoleCode,
                COALESCE(pa.workflowcode, '') AS PendingWorkflowCode,
                COALESCE(pa.sendercode, '') AS PendingSenderCode
            FROM taskcompletionapprovalrequest r
            LEFT JOIN pendingapproval pa
                ON pa.refno = r.requestno
               AND pa.module = @Module
               AND pa.submodule = @SubModule
            WHERE r.projectcode = @ProjectCode
              AND r.taskid = @TaskId
              AND r.requeststatus = 'Pending'
            ORDER BY pa.timestamp DESC, pa.autonumber DESC
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<
            TaskCompletionWorkflowRuntime>(
                new CommandDefinition(
                    sql,
                    new
                    {
                        ProjectCode = projectCode.Trim(),
                        TaskId = taskId.ToString(
                            CultureInfo.InvariantCulture),
                        Module = TaskCompletionWorkflowCodes.Module,
                        SubModule =
                            TaskCompletionWorkflowCodes.SubModule
                    },
                    transaction,
                    cancellationToken: cancellationToken));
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
                @RequestNo,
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
                    Module = TaskCompletionWorkflowCodes.Module,
                    RequestNo = requestNo.Trim(),
                    RoleCode = roleCode.Trim(),
                    WorkflowCode = workflowCode.Trim(),
                    SenderCode = senderCode.Trim(),
                    ResourceContactId = resourceContactId.Trim(),
                    SubModule =
                        TaskCompletionWorkflowCodes.SubModule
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
                    Module = TaskCompletionWorkflowCodes.Module,
                    SubModule =
                        TaskCompletionWorkflowCodes.SubModule,
                    RequestNo = requestNo.Trim(),
                    CurrentRoleCode = currentRoleCode.Trim()
                },
                transaction,
                cancellationToken: cancellationToken));

        if (deleted != 1)
        {
            throw new InvalidOperationException(
                "The current completion approval queue row " +
                "was missing or duplicated.");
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
        string roleCode,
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
                @RoleCode
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    RequestNo = requestNo.Trim(),
                    ResourceContactId = resourceContactId.Trim(),
                    WorkflowCode = workflowCode.Trim(),
                    AppCode = appCode.Trim(),
                    Action = action.Trim(),
                    Comment = comment.Trim(),
                    Level = level,
                    RoleName = roleName.Trim(),
                    RoleCode = roleCode.Trim()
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
            UPDATE taskcompletionapprovalrequest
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
                    RequestNo = requestNo.Trim(),
                    ExpectedRowVersion = expectedRowVersion,
                    NextRoleCode = nextRoleCode.Trim(),
                    ApprovalLevel = approvalLevel,
                    UserId = userId.Trim(),
                    RoleCode = roleCode.Trim(),
                    Comment = comment.Trim(),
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
            UPDATE taskcompletionapprovalrequest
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
                    RequestNo = requestNo.Trim(),
                    ExpectedRowVersion = expectedRowVersion,
                    Status = status.Trim(),
                    ApprovalLevel = approvalLevel,
                    UserId = userId.Trim(),
                    RoleCode = roleCode.Trim(),
                    Comment = comment.Trim(),
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
}
