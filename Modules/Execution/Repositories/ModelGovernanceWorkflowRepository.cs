using Dapper;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Intelligence.Repositories;

public sealed class ModelGovernanceWorkflowRepository
    : IModelGovernanceWorkflowRepository
{
    private readonly IDatabaseTransactionRunner _transactions;

    public ModelGovernanceWorkflowRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<ModelApprovalCommandResult> SubmitAsync(
        ModelApprovalSubmissionCommand command,
        ModelGovernanceWorkflowPreview workflow,
        string actorUserId,
        string actorAppCode,
        CancellationToken cancellationToken = default)
    {
        ValidateSubmission(command, workflow, actorUserId, actorAppCode);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var target = await GetModelForUpdateAsync(
                    connection,
                    transaction,
                    command.ModelVersionId,
                    token);

                if (target is null)
                {
                    return Failure(
                        "ModelNotFound",
                        "The model version was not found.");
                }

                if (target.RowVersion != command.ExpectedModelRowVersion)
                {
                    return Concurrency(
                        "The model version changed before submission. Reload and try again.");
                }

                if (!string.Equals(
                        target.Status,
                        ModelGovernanceWorkflowCodes.DraftModelStatus,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return Failure(
                        "InvalidState",
                        "Only a Draft model version can be submitted for approval.");
                }

                var activeKey = ModelGovernanceWorkflowCodes.BuildActiveKey(
                    target.ModelCode,
                    target.Version);

                const string duplicateSql = """
                    SELECT COUNT(*)
                    FROM executionintelligencemodelapprovalrequest
                    WHERE activekey = @ActiveKey
                      AND requeststatus = 'Pending';
                    """;

                var activeCount = await connection.ExecuteScalarAsync<int>(
                    new CommandDefinition(
                        duplicateSql,
                        new { ActiveKey = activeKey },
                        transaction,
                        cancellationToken: token));

                if (activeCount > 0)
                {
                    return Failure(
                        "ApprovalAlreadyPending",
                        "This model version already has an active approval request.");
                }

                var requestNo = BuildRequestNo(command.ModelVersionId);

                const string requestSql = """
                    INSERT INTO executionintelligencemodelapprovalrequest
                    (
                        requestno,
                        activekey,
                        modelversionid,
                        modelcode,
                        version,
                        submissioncommandid,
                        workflowcode,
                        currentrolecode,
                        requeststatus,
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
                        @ModelVersionId,
                        @ModelCode,
                        @Version,
                        @SubmissionCommandId,
                        @WorkflowCode,
                        @CurrentRoleCode,
                        'Pending',
                        @SubmissionComment,
                        @RequestedByUserId,
                        UTC_TIMESTAMP(6),
                        0,
                        1
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        requestSql,
                        new
                        {
                            RequestNo = requestNo,
                            ActiveKey = activeKey,
                            ModelVersionId = command.ModelVersionId.ToString(),
                            target.ModelCode,
                            target.Version,
                            SubmissionCommandId = command.CommandId.ToString(),
                            workflow.WorkflowCode,
                            CurrentRoleCode = workflow.FirstRoleCode,
                            SubmissionComment = command.Comment.Trim(),
                            RequestedByUserId = actorUserId.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                await InsertPendingApprovalAsync(
                    connection,
                    transaction,
                    requestNo,
                    workflow.FirstRoleCode,
                    workflow.WorkflowCode,
                    actorUserId,
                    actorUserId,
                    token);

                await InsertWorkflowTrailAsync(
                    connection,
                    transaction,
                    requestNo,
                    actorUserId,
                    workflow.WorkflowCode,
                    actorAppCode,
                    ModelGovernanceWorkflowCodes.SubmittedAction,
                    0,
                    "Requester",
                    actorUserId,
                    command.Comment,
                    token);

                const string updateModelSql = """
                    UPDATE executionintelligencemodelversion
                    SET
                        modelstatus = 'PendingApproval',
                        rowversion = rowversion + 1
                    WHERE modelversionid = @ModelVersionId
                      AND modelstatus = 'Draft'
                      AND rowversion = @ExpectedRowVersion;
                    """;

                var modelUpdated = await connection.ExecuteAsync(
                    new CommandDefinition(
                        updateModelSql,
                        new
                        {
                            ModelVersionId = command.ModelVersionId.ToString(),
                            ExpectedRowVersion = command.ExpectedModelRowVersion
                        },
                        transaction,
                        cancellationToken: token));

                if (modelUpdated != 1)
                {
                    throw new DBConcurrencyException(
                        "The model version changed while the approval request was being submitted.");
                }

                await InsertModelAuditAsync(
                    connection,
                    transaction,
                    command.ModelVersionId,
                    ModelGovernanceWorkflowCodes.SubmittedAction,
                    actorUserId,
                    command.Comment,
                    token);

                return new ModelApprovalCommandResult(
                    true,
                    "Submitted",
                    "The model version was submitted for approval.",
                    requestNo,
                    ModelGovernanceWorkflowCodes.PendingStatus,
                    workflow.FirstRoleCode,
                    command.ExpectedModelRowVersion + 1,
                    1);
            },
            connectionName: command.DatabaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ModelApprovalRuntime?> GetPendingRuntimeAsync(
        string databaseCode,
        Guid modelVersionId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        if (modelVersionId == Guid.Empty)
            throw new ArgumentException("Model version ID is required.");

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        r.requestno AS RequestNo,
                        COALESCE(r.activekey, '') AS ActiveKey,
                        r.modelversionid AS ModelVersionId,
                        r.modelcode AS ModelCode,
                        r.version AS Version,
                        r.workflowcode AS WorkflowCode,
                        r.currentrolecode AS CurrentRoleCode,
                        r.requeststatus AS RequestStatus,
                        r.requestedbyuserid AS RequestedByUserId,
                        r.approvallevel AS ApprovalLevel,
                        r.rowversion AS RequestRowVersion,
                        m.rowversion AS ModelRowVersion,
                        m.modelstatus AS ModelStatus
                    FROM executionintelligencemodelapprovalrequest r
                    INNER JOIN executionintelligencemodelversion m
                        ON m.modelversionid = r.modelversionid
                    WHERE r.modelversionid = @ModelVersionId
                      AND r.requeststatus = 'Pending'
                    ORDER BY r.requestedatutc DESC
                    LIMIT 1;
                    """;

                return await connection.QuerySingleOrDefaultAsync<ModelApprovalRuntime>(
                    new CommandDefinition(
                        sql,
                        new { ModelVersionId = modelVersionId.ToString() },
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<ModelApprovalCommandResult> DecideAsync(
        ModelApprovalDecisionCommand command,
        string actorUserId,
        string actorAppCode,
        string actorRoleCode,
        int actorRoleLevel,
        string? nextRoleCode,
        CancellationToken cancellationToken = default)
    {
        ValidateDecision(
            command,
            actorUserId,
            actorAppCode,
            actorRoleCode,
            actorRoleLevel);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var runtime = await GetRuntimeForUpdateAsync(
                    connection,
                    transaction,
                    command.ModelVersionId,
                    token);

                if (runtime is null)
                {
                    return Failure(
                        "ApprovalRequestNotFound",
                        "No pending approval request exists for this model version.");
                }

                if (runtime.ModelRowVersion != command.ExpectedModelRowVersion)
                {
                    return Concurrency(
                        "The model version changed before the decision was completed.");
                }

                if (!string.Equals(
                        runtime.CurrentRoleCode,
                        actorRoleCode,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return Failure(
                        "NotCurrentWorkflowApprover",
                        "The current user is not assigned to the active approval level.");
                }

                var pendingCount = await CountPendingRoleRowsAsync(
                    connection,
                    transaction,
                    runtime.RequestNo,
                    actorRoleCode,
                    token);

                if (pendingCount != 1)
                {
                    return Failure(
                        "WorkflowQueueInvalid",
                        "The active approval queue row is missing or duplicated.");
                }

                var decision = command.Decision.Trim();
                var isApprove = decision.Equals("Approve", StringComparison.OrdinalIgnoreCase);
                var isReject = decision.Equals("Reject", StringComparison.OrdinalIgnoreCase);
                var isReturn = decision.Equals("Return", StringComparison.OrdinalIgnoreCase);

                if (!isApprove && !isReject && !isReturn)
                {
                    return Failure(
                        "InvalidDecision",
                        "Decision must be Approve, Reject, or Return.");
                }

                if (isApprove && !string.IsNullOrWhiteSpace(nextRoleCode))
                {
                    await MovePendingApprovalAsync(
                        connection,
                        transaction,
                        runtime.RequestNo,
                        actorRoleCode,
                        nextRoleCode,
                        runtime.WorkflowCode,
                        actorUserId,
                        runtime.RequestedByUserId,
                        token);

                    const string advanceSql = """
                        UPDATE executionintelligencemodelapprovalrequest
                        SET
                            currentrolecode = @NextRoleCode,
                            approvallevel = @ApprovalLevel,
                            lastactionbyuserid = @ActorUserId,
                            lastactionrolecode = @ActorRoleCode,
                            lastactioncomment = @Comment,
                            lastactionatutc = UTC_TIMESTAMP(6),
                            rowversion = rowversion + 1
                        WHERE requestno = @RequestNo
                          AND requeststatus = 'Pending'
                          AND rowversion = @ExpectedRequestRowVersion;
                        """;

                    var advanced = await connection.ExecuteAsync(
                        new CommandDefinition(
                            advanceSql,
                            new
                            {
                                NextRoleCode = nextRoleCode.Trim(),
                                ApprovalLevel = actorRoleLevel,
                                ActorUserId = actorUserId.Trim(),
                                ActorRoleCode = actorRoleCode.Trim(),
                                Comment = command.Comment.Trim(),
                                runtime.RequestNo,
                                ExpectedRequestRowVersion = runtime.RequestRowVersion
                            },
                            transaction,
                            cancellationToken: token));

                    if (advanced != 1)
                        throw new DBConcurrencyException("The approval request changed during progression.");

                    await InsertWorkflowTrailAsync(
                        connection,
                        transaction,
                        runtime.RequestNo,
                        runtime.RequestedByUserId,
                        runtime.WorkflowCode,
                        actorAppCode,
                        ModelGovernanceWorkflowCodes.ApprovedAction,
                        actorRoleLevel,
                        actorRoleCode,
                        actorUserId,
                        command.Comment,
                        token);

                    await InsertModelAuditAsync(
                        connection,
                        transaction,
                        command.ModelVersionId,
                        "ApprovalAdvanced",
                        actorUserId,
                        command.Comment,
                        token);

                    return new ModelApprovalCommandResult(
                        true,
                        "ApprovalAdvanced",
                        $"Approval completed for role '{actorRoleCode}'. The request was routed to '{nextRoleCode}'.",
                        runtime.RequestNo,
                        ModelGovernanceWorkflowCodes.PendingStatus,
                        nextRoleCode,
                        runtime.ModelRowVersion,
                        runtime.RequestRowVersion + 1);
                }

                await DeleteCurrentPendingApprovalAsync(
                    connection,
                    transaction,
                    runtime.RequestNo,
                    actorRoleCode,
                    token);

                if (isApprove)
                {
                    await ActivateModelAsync(
                        connection,
                        transaction,
                        runtime,
                        actorUserId,
                        command.ExpectedModelRowVersion,
                        token);

                    await FinalizeRequestAsync(
                        connection,
                        transaction,
                        runtime,
                        ModelGovernanceWorkflowCodes.ApprovedStatus,
                        actorUserId,
                        actorRoleCode,
                        command.Comment,
                        actorRoleLevel,
                        token);

                    await InsertWorkflowTrailAsync(
                        connection,
                        transaction,
                        runtime.RequestNo,
                        runtime.RequestedByUserId,
                        runtime.WorkflowCode,
                        actorAppCode,
                        ModelGovernanceWorkflowCodes.ApprovedAction,
                        actorRoleLevel,
                        actorRoleCode,
                        actorUserId,
                        command.Comment,
                        token);

                    await InsertModelAuditAsync(
                        connection,
                        transaction,
                        command.ModelVersionId,
                        ModelGovernanceWorkflowCodes.ActivatedAction,
                        actorUserId,
                        command.Comment,
                        token);

                    return new ModelApprovalCommandResult(
                        true,
                        "ApprovedAndActivated",
                        "Final approval completed. The model version is now active.",
                        runtime.RequestNo,
                        ModelGovernanceWorkflowCodes.ApprovedStatus,
                        null,
                        runtime.ModelRowVersion + 1,
                        runtime.RequestRowVersion + 1);
                }

                var terminalRequestStatus = isReject
                    ? ModelGovernanceWorkflowCodes.RejectedStatus
                    : ModelGovernanceWorkflowCodes.ReturnedStatus;

                var terminalModelStatus = isReject
                    ? ModelGovernanceWorkflowCodes.RejectedModelStatus
                    : ModelGovernanceWorkflowCodes.DraftModelStatus;

                await UpdateTerminalModelAsync(
                    connection,
                    transaction,
                    runtime.ModelVersionId,
                    command.ExpectedModelRowVersion,
                    terminalModelStatus,
                    token);

                await FinalizeRequestAsync(
                    connection,
                    transaction,
                    runtime,
                    terminalRequestStatus,
                    actorUserId,
                    actorRoleCode,
                    command.Comment,
                    actorRoleLevel,
                    token);

                var action = isReject
                    ? ModelGovernanceWorkflowCodes.RejectedAction
                    : ModelGovernanceWorkflowCodes.ReturnedAction;

                await InsertWorkflowTrailAsync(
                    connection,
                    transaction,
                    runtime.RequestNo,
                    runtime.RequestedByUserId,
                    runtime.WorkflowCode,
                    actorAppCode,
                    action,
                    actorRoleLevel,
                    actorRoleCode,
                    actorUserId,
                    command.Comment,
                    token);

                await InsertModelAuditAsync(
                    connection,
                    transaction,
                    command.ModelVersionId,
                    action,
                    actorUserId,
                    command.Comment,
                    token);

                return new ModelApprovalCommandResult(
                    true,
                    isReject ? "Rejected" : "ReturnedToDraft",
                    isReject
                        ? "The model version was rejected."
                        : "The model version was returned to Draft for correction.",
                    runtime.RequestNo,
                    terminalRequestStatus,
                    null,
                    runtime.ModelRowVersion + 1,
                    runtime.RequestRowVersion + 1);
            },
            connectionName: command.DatabaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<IReadOnlyList<ModelApprovalQueueItem>> GetPendingForRoleAsync(
        string databaseCode,
        string roleCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(roleCode);

        return _transactions.ExecuteAsync<IReadOnlyList<ModelApprovalQueueItem>>(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        r.requestno AS RequestNo,
                        r.modelversionid AS ModelVersionId,
                        r.modelcode AS ModelCode,
                        r.version AS Version,
                        r.workflowcode AS WorkflowCode,
                        r.currentrolecode AS CurrentRoleCode,
                        r.approvallevel AS ApprovalLevel,
                        r.requestedbyuserid AS RequestedByUserId,
                        r.requestedatutc AS RequestedAtUtc,
                        r.submissioncomment AS SubmissionComment,
                        r.rowversion AS RequestRowVersion,
                        m.rowversion AS ModelRowVersion
                    FROM executionintelligencemodelapprovalrequest r
                    INNER JOIN executionintelligencemodelversion m
                        ON m.modelversionid = r.modelversionid
                    INNER JOIN pendingapproval p
                        ON p.refno = r.requestno
                       AND p.module = @Module
                       AND p.submodule = @SubModule
                       AND p.rolecode = @RoleCode
                    WHERE r.requeststatus = 'Pending'
                      AND r.currentrolecode = @RoleCode
                    ORDER BY r.requestedatutc ASC;
                    """;

                var rows = await connection.QueryAsync<ModelApprovalQueueItem>(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            Module = ModelGovernanceWorkflowCodes.Module,
                            SubModule = ModelGovernanceWorkflowCodes.SubModule,
                            RoleCode = roleCode.Trim()
                        },
                        transaction,
                        cancellationToken: token));

                return rows.ToArray();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private static async Task<ModelRow?> GetModelForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid modelVersionId,
        CancellationToken token)
    {
        const string sql = """
            SELECT
                modelversionid AS ModelVersionId,
                modelcode AS ModelCode,
                version AS Version,
                modelstatus AS Status,
                rowversion AS RowVersion
            FROM executionintelligencemodelversion
            WHERE modelversionid = @ModelVersionId
            FOR UPDATE;
            """;

        return await connection.QuerySingleOrDefaultAsync<ModelRow>(
            new CommandDefinition(
                sql,
                new { ModelVersionId = modelVersionId.ToString() },
                transaction,
                cancellationToken: token));
    }

    private static async Task<ModelApprovalRuntime?> GetRuntimeForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid modelVersionId,
        CancellationToken token)
    {
        const string sql = """
            SELECT
                r.requestno AS RequestNo,
                COALESCE(r.activekey, '') AS ActiveKey,
                r.modelversionid AS ModelVersionId,
                r.modelcode AS ModelCode,
                r.version AS Version,
                r.workflowcode AS WorkflowCode,
                r.currentrolecode AS CurrentRoleCode,
                r.requeststatus AS RequestStatus,
                r.requestedbyuserid AS RequestedByUserId,
                r.approvallevel AS ApprovalLevel,
                r.rowversion AS RequestRowVersion,
                m.rowversion AS ModelRowVersion,
                m.modelstatus AS ModelStatus
            FROM executionintelligencemodelapprovalrequest r
            INNER JOIN executionintelligencemodelversion m
                ON m.modelversionid = r.modelversionid
            WHERE r.modelversionid = @ModelVersionId
              AND r.requeststatus = 'Pending'
            ORDER BY r.requestedatutc DESC
            LIMIT 1
            FOR UPDATE;
            """;

        return await connection.QuerySingleOrDefaultAsync<ModelApprovalRuntime>(
            new CommandDefinition(
                sql,
                new { ModelVersionId = modelVersionId.ToString() },
                transaction,
                cancellationToken: token));
    }

    private static Task InsertPendingApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string roleCode,
        string workflowCode,
        string senderCode,
        string resourceId,
        CancellationToken token)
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
                @ResourceId,
                @SubModule
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    Module = ModelGovernanceWorkflowCodes.Module,
                    RequestNo = requestNo.Trim(),
                    RoleCode = roleCode.Trim(),
                    WorkflowCode = workflowCode.Trim(),
                    SenderCode = senderCode.Trim(),
                    ResourceId = resourceId.Trim(),
                    SubModule = ModelGovernanceWorkflowCodes.SubModule
                },
                transaction,
                cancellationToken: token));
    }

    private static async Task MovePendingApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string currentRoleCode,
        string nextRoleCode,
        string workflowCode,
        string senderCode,
        string resourceId,
        CancellationToken token)
    {
        await DeleteCurrentPendingApprovalAsync(
            connection,
            transaction,
            requestNo,
            currentRoleCode,
            token);

        await InsertPendingApprovalAsync(
            connection,
            transaction,
            requestNo,
            nextRoleCode,
            workflowCode,
            senderCode,
            resourceId,
            token);
    }

    private static async Task DeleteCurrentPendingApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string roleCode,
        CancellationToken token)
    {
        const string sql = """
            DELETE FROM pendingapproval
            WHERE module = @Module
              AND submodule = @SubModule
              AND refno = @RequestNo
              AND rolecode = @RoleCode;
            """;

        var deleted = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    Module = ModelGovernanceWorkflowCodes.Module,
                    SubModule = ModelGovernanceWorkflowCodes.SubModule,
                    RequestNo = requestNo.Trim(),
                    RoleCode = roleCode.Trim()
                },
                transaction,
                cancellationToken: token));

        if (deleted != 1)
        {
            throw new InvalidOperationException(
                "The current model approval queue row was missing or duplicated.");
        }
    }

    private static Task<int> CountPendingRoleRowsAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string roleCode,
        CancellationToken token)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM pendingapproval
            WHERE module = @Module
              AND submodule = @SubModule
              AND refno = @RequestNo
              AND rolecode = @RoleCode;
            """;

        return connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                sql,
                new
                {
                    Module = ModelGovernanceWorkflowCodes.Module,
                    SubModule = ModelGovernanceWorkflowCodes.SubModule,
                    RequestNo = requestNo.Trim(),
                    RoleCode = roleCode.Trim()
                },
                transaction,
                cancellationToken: token));
    }

    private static Task InsertWorkflowTrailAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string requestNo,
        string resourceId,
        string workflowCode,
        string appCode,
        string action,
        int level,
        string roleName,
        string roleCode,
        string comment,
        CancellationToken token)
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
                @ResourceId,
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
                    ResourceId = resourceId.Trim(),
                    WorkflowCode = workflowCode.Trim(),
                    AppCode = appCode.Trim(),
                    Action = action.Trim(),
                    Comment = comment.Trim(),
                    Level = level,
                    RoleName = roleName.Trim(),
                    RoleCode = roleCode.Trim()
                },
                transaction,
                cancellationToken: token));
    }

    private static Task InsertModelAuditAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid modelVersionId,
        string action,
        string actorUserId,
        string comment,
        CancellationToken token)
    {
        const string sql = """
            INSERT INTO executionintelligencemodelaudit
            (
                auditid,
                modelversionid,
                action,
                actoruserid,
                comment,
                createdatutc
            )
            VALUES
            (
                UUID(),
                @ModelVersionId,
                @Action,
                @ActorUserId,
                @Comment,
                UTC_TIMESTAMP(6)
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ModelVersionId = modelVersionId.ToString(),
                    Action = action.Trim(),
                    ActorUserId = actorUserId.Trim(),
                    Comment = comment.Trim()
                },
                transaction,
                cancellationToken: token));
    }

    private static async Task ActivateModelAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ModelApprovalRuntime runtime,
        string actorUserId,
        long expectedModelRowVersion,
        CancellationToken token)
    {
        const string activateSql = """
            UPDATE executionintelligencemodelversion
            SET
                modelstatus = 'Active',
                approvedbyuserid = @ActorUserId,
                approvedatutc = UTC_TIMESTAMP(6),
                rowversion = rowversion + 1
            WHERE modelversionid = @ModelVersionId
              AND modelstatus = 'PendingApproval'
              AND rowversion = @ExpectedRowVersion;
            """;

        var activated = await connection.ExecuteAsync(
            new CommandDefinition(
                activateSql,
                new
                {
                    ActorUserId = actorUserId.Trim(),
                    ModelVersionId = runtime.ModelVersionId.ToString(),
                    ExpectedRowVersion = expectedModelRowVersion
                },
                transaction,
                cancellationToken: token));

        if (activated != 1)
            throw new DBConcurrencyException("The model version changed before activation.");

        const string retireSql = """
            UPDATE executionintelligencemodelversion
            SET
                modelstatus = 'Retired',
                effectivetoutc = UTC_TIMESTAMP(6),
                rowversion = rowversion + 1
            WHERE modelcode = @ModelCode
              AND modelversionid <> @ModelVersionId
              AND modelstatus = 'Active';
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                retireSql,
                new
                {
                    runtime.ModelCode,
                    ModelVersionId = runtime.ModelVersionId.ToString()
                },
                transaction,
                cancellationToken: token));
    }

    private static async Task UpdateTerminalModelAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid modelVersionId,
        long expectedModelRowVersion,
        string modelStatus,
        CancellationToken token)
    {
        const string sql = """
            UPDATE executionintelligencemodelversion
            SET
                modelstatus = @ModelStatus,
                rowversion = rowversion + 1
            WHERE modelversionid = @ModelVersionId
              AND modelstatus = 'PendingApproval'
              AND rowversion = @ExpectedRowVersion;
            """;

        var updated = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ModelStatus = modelStatus.Trim(),
                    ModelVersionId = modelVersionId.ToString(),
                    ExpectedRowVersion = expectedModelRowVersion
                },
                transaction,
                cancellationToken: token));

        if (updated != 1)
            throw new DBConcurrencyException("The model version changed before the terminal decision.");
    }

    private static async Task FinalizeRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ModelApprovalRuntime runtime,
        string requestStatus,
        string actorUserId,
        string actorRoleCode,
        string comment,
        int approvalLevel,
        CancellationToken token)
    {
        const string sql = """
            UPDATE executionintelligencemodelapprovalrequest
            SET
                activekey = NULL,
                currentrolecode = '',
                requeststatus = @RequestStatus,
                approvallevel = @ApprovalLevel,
                lastactionbyuserid = @ActorUserId,
                lastactionrolecode = @ActorRoleCode,
                lastactioncomment = @Comment,
                lastactionatutc = UTC_TIMESTAMP(6),
                completedatutc = UTC_TIMESTAMP(6),
                rowversion = rowversion + 1
            WHERE requestno = @RequestNo
              AND requeststatus = 'Pending'
              AND rowversion = @ExpectedRequestRowVersion;
            """;

        var finalized = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    RequestStatus = requestStatus.Trim(),
                    ApprovalLevel = approvalLevel,
                    ActorUserId = actorUserId.Trim(),
                    ActorRoleCode = actorRoleCode.Trim(),
                    Comment = comment.Trim(),
                    runtime.RequestNo,
                    ExpectedRequestRowVersion = runtime.RequestRowVersion
                },
                transaction,
                cancellationToken: token));

        if (finalized != 1)
            throw new DBConcurrencyException("The approval request changed before finalization.");
    }

    private static string BuildRequestNo(Guid modelVersionId) =>
        $"MG-{DateTime.UtcNow:yyyyMMddHHmmssfff}-{modelVersionId:N}";

    private static ModelApprovalCommandResult Failure(
        string code,
        string message) =>
        new(false, code, message);

    private static ModelApprovalCommandResult Concurrency(string message) =>
        new(false, "ConcurrencyConflict", message, IsConcurrencyConflict: true);

    private static void ValidateSubmission(
        ModelApprovalSubmissionCommand command,
        ModelGovernanceWorkflowPreview workflow,
        string actorUserId,
        string actorAppCode)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentNullException.ThrowIfNull(workflow);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.DatabaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorAppCode);

        if (command.CommandId == Guid.Empty)
            throw new ArgumentException("Command ID is required.");
        if (command.ModelVersionId == Guid.Empty)
            throw new ArgumentException("Model version ID is required.");
        if (command.ExpectedModelRowVersion <= 0)
            throw new ArgumentException("Expected model row version is required.");
        if (command.Comment.Trim().Length is < 10 or > 2000)
            throw new ArgumentException("Submission comment must contain 10 to 2000 characters.");
        if (!workflow.IsConfigured)
            throw new InvalidOperationException("An active model governance workflow is required.");
    }

    private static void ValidateDecision(
        ModelApprovalDecisionCommand command,
        string actorUserId,
        string actorAppCode,
        string actorRoleCode,
        int actorRoleLevel)
    {
        ArgumentNullException.ThrowIfNull(command);
        ArgumentException.ThrowIfNullOrWhiteSpace(command.DatabaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorAppCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(actorRoleCode);

        if (command.CommandId == Guid.Empty)
            throw new ArgumentException("Command ID is required.");
        if (command.ModelVersionId == Guid.Empty)
            throw new ArgumentException("Model version ID is required.");
        if (command.ExpectedModelRowVersion <= 0)
            throw new ArgumentException("Expected model row version is required.");
        if (command.Comment.Trim().Length is < 10 or > 2000)
            throw new ArgumentException("Decision comment must contain 10 to 2000 characters.");
        if (actorRoleLevel <= 0)
            throw new ArgumentException("A valid workflow role level is required.");
    }

    private sealed record ModelRow
    {
        public Guid ModelVersionId { get; init; }
        public string ModelCode { get; init; } = string.Empty;
        public string Version { get; init; } = string.Empty;
        public string Status { get; init; } = string.Empty;
        public long RowVersion { get; init; }
    }
}
