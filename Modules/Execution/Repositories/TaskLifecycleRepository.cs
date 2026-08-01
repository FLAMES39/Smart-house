using Dapper;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using System.Data;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskLifecycleRepository : ITaskLifecycleRepository
{
    public Task<TaskProgressCommandJournalRecord?> GetCommandForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                commandid AS CommandId,
                commandstatus AS CommandStatus,
                resultjson AS ResultJson
            FROM taskexecutioncommand
            WHERE commandid = @CommandId
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<TaskProgressCommandJournalRecord>(
            new CommandDefinition(
                sql,
                new { CommandId = commandId.ToString("D") },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> TryInsertCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskProgressCommandEnvelope envelope,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT IGNORE INTO taskexecutioncommand
            (
                commandid,
                correlationid,
                projectcode,
                taskid,
                commandcode,
                expectedversion,
                commandstatus,
                requestedbyuserid,
                requestedatutc,
                source,
                comment,
                requestjson
            )
            VALUES
            (
                @CommandId,
                @CorrelationId,
                @ProjectCode,
                @TaskId,
                @CommandCode,
                @ExpectedVersion,
                'Processing',
                @RequestedByUserId,
                @RequestedAtUtc,
                @Source,
                @Comment,
                @RequestJson
            );
            """;

        var affected = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    CommandId = envelope.CommandId.ToString("D"),
                    CorrelationId = envelope.CorrelationId.ToString("D"),
                    envelope.ProjectCode,
                    TaskId = ToTaskId(envelope.TaskId),
                    envelope.CommandCode,
                    envelope.ExpectedVersion,
                    envelope.RequestedByUserId,
                    envelope.RequestedAtUtc,
                    Source = Limit(envelope.Source, 100),
                    Comment = LimitNullable(envelope.Comment, 2000),
                    envelope.RequestJson
                },
                transaction,
                cancellationToken: cancellationToken));

        return affected == 1;
    }

    public Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        string commandStatus,
        string resultCode,
        string resultMessage,
        string resultJson,
        DateTime completedAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskexecutioncommand
            SET
                commandstatus = @CommandStatus,
                resultcode = @ResultCode,
                resultmessage = @ResultMessage,
                resultjson = @ResultJson,
                completedatutc = @CompletedAtUtc
            WHERE commandid = @CommandId;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    CommandId = commandId.ToString("D"),
                    CommandStatus = Limit(commandStatus, 30),
                    ResultCode = Limit(resultCode, 100),
                    ResultMessage = Limit(resultMessage, 2000),
                    ResultJson = resultJson,
                    CompletedAtUtc = completedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<TaskLifecycleTaskSnapshot?> GetTaskForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                TRIM(projectid) AS ProjectCode,
                CAST(id AS SIGNED) AS TaskId,
                COALESCE(name, '') AS Name,
                CAST(NULLIF(TRIM(parentid), '') AS SIGNED) AS ParentTaskId,
                NULLIF(TRIM(predecessor), '') AS Predecessor,
                CAST(COALESCE(NULLIF(TRIM(progress), ''), '0') AS DECIMAL(18,4)) AS Progress,
                CAST(COALESCE(NULLIF(TRIM(work), ''), '0') AS DECIMAL(18,4)) AS Work,
                COALESCE(notes, '') AS Notes,
                COALESCE(status, '') AS Status,
                STR_TO_DATE(NULLIF(TRIM(startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(enddate), ''), '%Y-%m-%d') AS EndDate
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<TaskLifecycleTaskSnapshot>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToTaskId(taskId)
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<TaskExecutionRecord?> GetExecutionForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                projectcode AS ProjectCode,
                CAST(taskid AS SIGNED) AS TaskId,
                executionstate AS StateText,
                executionphase AS PhaseText,
                version AS Version,
                COALESCE(lastcommandcode, '') AS LastCommandCode,
                lastchangedatutc AS LastChangedAtUtc,
                previousoperationalstate AS PreviousOperationalStateText,
                statereasoncode AS StateReasonCode,
                statereason AS StateReason,
                stateowneruserid AS StateOwnerUserId,
                stateeffectiveatutc AS StateEffectiveAtUtc,
                expectedresolutionatutc AS ExpectedResolutionAtUtc,
                pausedatutc AS PausedAtUtc,
                blockedatutc AS BlockedAtUtc,
                cancelledatutc AS CancelledAtUtc,
                reopenedatutc AS ReopenedAtUtc,
                lifecyclemetadatajson AS LifecycleMetadataJson
            FROM taskexecutionstate
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        var row = await connection.QuerySingleOrDefaultAsync<ExecutionRow>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToTaskId(taskId)
                },
                transaction,
                cancellationToken: cancellationToken));

        if (row is null)
            return null;

        return new TaskExecutionRecord
        {
            ProjectCode = row.ProjectCode,
            TaskId = row.TaskId,
            State = ParseState(row.StateText),
            Phase = ParsePhase(row.PhaseText),
            Version = row.Version,
            LastCommandCode = row.LastCommandCode,
            LastChangedAtUtc = Utc(row.LastChangedAtUtc),
            PreviousOperationalState = ParseNullableState(
                row.PreviousOperationalStateText),
            StateReasonCode = row.StateReasonCode,
            StateReason = row.StateReason,
            StateOwnerUserId = row.StateOwnerUserId,
            StateEffectiveAtUtc = Utc(row.StateEffectiveAtUtc),
            ExpectedResolutionAtUtc = Utc(row.ExpectedResolutionAtUtc),
            PausedAtUtc = Utc(row.PausedAtUtc),
            BlockedAtUtc = Utc(row.BlockedAtUtc),
            CancelledAtUtc = Utc(row.CancelledAtUtc),
            ReopenedAtUtc = Utc(row.ReopenedAtUtc),
            LifecycleMetadataJson = row.LifecycleMetadataJson
        };
    }

    public async Task<bool> HasChildrenAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM tasks
            WHERE projectid = @ProjectCode
              AND parentid = @TaskId;
            """;

        var count = await connection.ExecuteScalarAsync<int>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToTaskId(taskId)
                },
                transaction,
                cancellationToken: cancellationToken));

        return count > 0;
    }

    public async Task<IReadOnlyList<TaskAssignmentReadinessSnapshot>>
        GetAssignmentsForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int taskId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                COALESCE(resourceid, 0) AS ResourceId,
                CAST(COALESCE(unit, 0) AS DECIMAL(18,4)) AS Unit,
                COALESCE(isactive, 1) AS IsActive,
                COALESCE(allocationstatus, 'Active') AS AllocationStatus
            FROM assignments
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
            ORDER BY autonumber
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<TaskAssignmentReadinessSnapshot>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode, TaskId = taskId },
                transaction,
                cancellationToken: cancellationToken));

        return rows.AsList();
    }

    public async Task<IReadOnlyList<TaskDependencySnapshot>>
        GetPredecessorsForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            IReadOnlyCollection<int> taskIds,
            CancellationToken cancellationToken)
    {
        if (taskIds.Count == 0)
            return Array.Empty<TaskDependencySnapshot>();

        const string sql = """
            SELECT
                CAST(id AS SIGNED) AS TaskId,
                COALESCE(name, '') AS Name,
                CAST(COALESCE(NULLIF(TRIM(progress), ''), '0') AS DECIMAL(18,4)) AS Progress,
                STR_TO_DATE(NULLIF(TRIM(startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(enddate), ''), '%Y-%m-%d') AS EndDate
            FROM tasks
            WHERE projectid = @ProjectCode
              AND CAST(id AS SIGNED) IN @TaskIds
            ORDER BY CAST(id AS SIGNED)
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<TaskDependencySnapshot>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode, TaskIds = taskIds },
                transaction,
                cancellationToken: cancellationToken));

        return rows.AsList();
    }

    public Task<int> UpdateLegacyTaskAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        string status,
        decimal? progress,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE tasks
            SET
                status = @Status,
                progress = CASE
                    WHEN @Progress IS NULL THEN progress
                    ELSE @Progress
                END
            WHERE projectid = @ProjectCode
              AND id = @TaskId;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToTaskId(taskId),
                    Status = Limit(status, 100),
                    Progress = progress
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<int> UpdateLifecycleStateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        long expectedVersion,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
        TaskExecutionState? previousOperationalState,
        string? reasonCode,
        string? reason,
        string? ownerUserId,
        DateTime? expectedResolutionAtUtc,
        string? verificationStatus,
        string? blockReasonCode,
        string? blockReason,
        DateTime? pausedAtUtc,
        DateTime? blockedAtUtc,
        DateTime? cancelledAtUtc,
        DateTime? reopenedAtUtc,
        string? lifecycleMetadataJson,
        Guid commandId,
        string commandCode,
        string userId,
        DateTime changedAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskexecutionstate
            SET
                executionstate = @ExecutionState,
                executionphase = @ExecutionPhase,
                previousoperationalstate = @PreviousOperationalState,
                statereasoncode = @StateReasonCode,
                statereason = @StateReason,
                stateowneruserid = @StateOwnerUserId,
                stateeffectiveatutc = @ChangedAtUtc,
                expectedresolutionatutc = @ExpectedResolutionAtUtc,
                verificationstatus = @VerificationStatus,
                blockreasoncode = @BlockReasonCode,
                blockreason = @BlockReason,
                pausedatutc = @PausedAtUtc,
                blockedatutc = @BlockedAtUtc,
                cancelledatutc = @CancelledAtUtc,
                reopenedatutc = @ReopenedAtUtc,
                lifecyclemetadatajson = @LifecycleMetadataJson,
                version = version + 1,
                lastcommandid = @CommandId,
                lastcommandcode = @CommandCode,
                lastchangedbyuserid = @UserId,
                lastchangedatutc = @ChangedAtUtc
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND version = @ExpectedVersion;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToTaskId(taskId),
                    ExpectedVersion = expectedVersion,
                    ExecutionState = newState.ToString(),
                    ExecutionPhase = newPhase.ToString(),
                    PreviousOperationalState = previousOperationalState?.ToString(),
                    StateReasonCode = LimitNullable(reasonCode, 100),
                    StateReason = LimitNullable(reason, 2000),
                    StateOwnerUserId = LimitNullable(ownerUserId, 50),
                    ExpectedResolutionAtUtc = expectedResolutionAtUtc,
                    VerificationStatus = LimitNullable(verificationStatus, 30),
                    BlockReasonCode = LimitNullable(blockReasonCode, 100),
                    BlockReason = LimitNullable(blockReason, 1000),
                    PausedAtUtc = pausedAtUtc,
                    BlockedAtUtc = blockedAtUtc,
                    CancelledAtUtc = cancelledAtUtc,
                    ReopenedAtUtc = reopenedAtUtc,
                    LifecycleMetadataJson = lifecycleMetadataJson,
                    CommandId = commandId.ToString("D"),
                    CommandCode = Limit(commandCode, 50),
                    UserId = Limit(userId, 50),
                    ChangedAtUtc = changedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task InsertHistoryAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        TaskLifecycleTaskSnapshot task,
        string commandCode,
        TaskExecutionRecord previousExecution,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
        decimal newProgress,
        long newVersion,
        string userId,
        DateTime occurredAtUtc,
        string source,
        string? comment,
        string? metadataJson,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO taskexecutionhistory
            (
                eventid,
                commandid,
                correlationid,
                projectcode,
                taskid,
                commandcode,
                previousstate,
                newstate,
                previousphase,
                newphase,
                previousprogress,
                newprogress,
                previousversion,
                newversion,
                performedbyuserid,
                performedatutc,
                source,
                comment,
                metadatajson
            )
            VALUES
            (
                @EventId,
                @CommandId,
                @CorrelationId,
                @ProjectCode,
                @TaskId,
                @CommandCode,
                @PreviousState,
                @NewState,
                @PreviousPhase,
                @NewPhase,
                @PreviousProgress,
                @NewProgress,
                @PreviousVersion,
                @NewVersion,
                @UserId,
                @OccurredAtUtc,
                @Source,
                @Comment,
                @MetadataJson
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    EventId = eventId.ToString("D"),
                    CommandId = commandId.ToString("D"),
                    CorrelationId = correlationId.ToString("D"),
                    task.ProjectCode,
                    TaskId = ToTaskId(task.TaskId),
                    CommandCode = Limit(commandCode, 50),
                    PreviousState = previousExecution.State.ToString(),
                    NewState = newState.ToString(),
                    PreviousPhase = previousExecution.Phase.ToString(),
                    NewPhase = newPhase.ToString(),
                    PreviousProgress = task.Progress,
                    NewProgress = newProgress,
                    PreviousVersion = previousExecution.Version,
                    NewVersion = newVersion,
                    UserId = Limit(userId, 50),
                    OccurredAtUtc = occurredAtUtc,
                    Source = Limit(source, 100),
                    Comment = LimitNullable(comment, 2000),
                    MetadataJson = metadataJson
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task InsertOutboxAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
        string eventType,
        string payloadJson,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO taskexecutionoutbox
            (
                eventid,
                commandid,
                correlationid,
                aggregatetype,
                aggregateid,
                eventtype,
                payloadjson,
                outboxstatus,
                occurredatutc,
                availableatutc
            )
            VALUES
            (
                @EventId,
                @CommandId,
                @CorrelationId,
                'TaskExecution',
                @AggregateId,
                @EventType,
                @PayloadJson,
                'Pending',
                @OccurredAtUtc,
                @OccurredAtUtc
            );
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    EventId = eventId.ToString("D"),
                    CommandId = commandId.ToString("D"),
                    CorrelationId = correlationId.ToString("D"),
                    AggregateId = $"{projectCode}:{taskId}",
                    EventType = Limit(eventType, 150),
                    PayloadJson = payloadJson,
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static string ToTaskId(int taskId) =>
        taskId.ToString(CultureInfo.InvariantCulture);

    private static TaskExecutionState ParseState(string value) =>
        Enum.TryParse<TaskExecutionState>(value, true, out var state)
            ? state
            : throw new InvalidOperationException(
                $"Unknown execution state '{value}'.");

    private static TaskExecutionPhase ParsePhase(string value) =>
        Enum.TryParse<TaskExecutionPhase>(value, true, out var phase)
            ? phase
            : throw new InvalidOperationException(
                $"Unknown execution phase '{value}'.");

    private static TaskExecutionState? ParseNullableState(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : ParseState(value);

    private static DateTime Utc(DateTime value) =>
        DateTime.SpecifyKind(value, DateTimeKind.Utc);

    private static DateTime? Utc(DateTime? value) =>
        value.HasValue
            ? DateTime.SpecifyKind(value.Value, DateTimeKind.Utc)
            : null;

    private static string Limit(string? value, int max)
    {
        var normalized = value?.Trim() ?? string.Empty;
        return normalized.Length <= max ? normalized : normalized[..max];
    }

    private static string? LimitNullable(string? value, int max)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var normalized = value.Trim();
        return normalized.Length <= max
            ? normalized
            : normalized[..max];
    }

    private sealed class ExecutionRow
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public string StateText { get; init; } = string.Empty;
        public string PhaseText { get; init; } = string.Empty;
        public long Version { get; init; }
        public string LastCommandCode { get; init; } = string.Empty;
        public DateTime LastChangedAtUtc { get; init; }
        public string? PreviousOperationalStateText { get; init; }
        public string? StateReasonCode { get; init; }
        public string? StateReason { get; init; }
        public string? StateOwnerUserId { get; init; }
        public DateTime? StateEffectiveAtUtc { get; init; }
        public DateTime? ExpectedResolutionAtUtc { get; init; }
        public DateTime? PausedAtUtc { get; init; }
        public DateTime? BlockedAtUtc { get; init; }
        public DateTime? CancelledAtUtc { get; init; }
        public DateTime? ReopenedAtUtc { get; init; }
        public string? LifecycleMetadataJson { get; init; }
    }
}
