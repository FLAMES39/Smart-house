using Dapper;
using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskExecutionRepository : ITaskExecutionRepository
{
    public async Task<ExecutionCommandJournalRecord?> GetCommandAsync(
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

        return await connection.QuerySingleOrDefaultAsync<ExecutionCommandJournalRecord>(
            new CommandDefinition(
                sql,
                new { CommandId = commandId.ToString("D") },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> TryInsertCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        StartTaskCommand command,
        string projectCode,
        string requestedByUserId,
        Guid correlationId,
        string requestJson,
        DateTime requestedAtUtc,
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
                'StartTask',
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
                    CommandId = command.CommandId.ToString("D"),
                    CorrelationId = correlationId.ToString("D"),
                    ProjectCode = projectCode,
                    command.TaskId,
                    command.ExpectedVersion,
                    RequestedByUserId = requestedByUserId,
                    RequestedAtUtc = requestedAtUtc,
                    Source = NormalizeSource(command.Source),
                    Comment = NormalizeOptional(command.Comment),
                    RequestJson = requestJson
                },
                transaction,
                cancellationToken: cancellationToken));

        return affected == 1;
    }

    public async Task<TaskExecutionTaskSnapshot?> GetTaskForUpdateAsync(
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
                NULLIF(TRIM(parentid), '') AS ParentId,
                NULLIF(TRIM(predecessor), '') AS Predecessor,
                CAST(COALESCE(NULLIF(TRIM(progress), ''), '0')
                     AS DECIMAL(18,4)) AS Progress,
                COALESCE(status, '') AS Status,
                STR_TO_DATE(NULLIF(TRIM(startdate), ''), '%Y-%m-%d')
                    AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(enddate), ''), '%Y-%m-%d')
                    AS EndDate
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        return await connection.QuerySingleOrDefaultAsync<TaskExecutionTaskSnapshot>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode, TaskId = taskId },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<TaskExecutionRecord?> GetExecutionStateForUpdateAsync(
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
                lastcommandcode AS LastCommandCode,
                lastchangedatutc AS LastChangedAtUtc
            FROM taskexecutionstate
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        var row = await connection.QuerySingleOrDefaultAsync<ExecutionStateRow>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode, TaskId = taskId },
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
            LastChangedAtUtc = row.LastChangedAtUtc
        };
    }

    public async Task InsertInitialExecutionStateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskExecutionTaskSnapshot task,
        string userId,
        DateTime changedAtUtc,
        CancellationToken cancellationToken)
    {
        var state = ResolveInitialState(task);
        var phase = ResolvePhase(state);

        const string sql = """
            INSERT INTO taskexecutionstate
            (
                projectcode,
                taskid,
                executionstate,
                executionphase,
                version,
                lastcommandcode,
                lastchangedbyuserid,
                lastchangedatutc,
                createdatutc
            )
            VALUES
            (
                @ProjectCode,
                @TaskId,
                @ExecutionState,
                @ExecutionPhase,
                1,
                'AutomaticInitialization',
                @UserId,
                @ChangedAtUtc,
                @ChangedAtUtc
            )
            ON DUPLICATE KEY UPDATE
                projectcode = VALUES(projectcode);
            """;

        await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    task.ProjectCode,
                    task.TaskId,
                    ExecutionState = state.ToString(),
                    ExecutionPhase = phase.ToString(),
                    UserId = userId,
                    ChangedAtUtc = changedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<bool> HasChildTasksAsync(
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
                new { ProjectCode = projectCode, TaskId = taskId },
                transaction,
                cancellationToken: cancellationToken));

        return count > 0;
    }

    public async Task<IReadOnlyList<TaskAssignmentSnapshot>>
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
                COALESCE(ResourceId, 0) AS ResourceId,
                CAST(COALESCE(Unit, 0) AS DECIMAL(18,4)) AS Unit,
                COALESCE(isactive, 1) AS IsActive,
                COALESCE(allocationstatus, 'Active') AS AllocationStatus
            FROM assignments
            WHERE ProjectCode = @ProjectCode
              AND TaskId = @TaskId
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<TaskAssignmentSnapshot>(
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
            IReadOnlyCollection<int> predecessorTaskIds,
            CancellationToken cancellationToken)
    {
        if (predecessorTaskIds.Count == 0)
            return Array.Empty<TaskDependencySnapshot>();

        const string sql = """
            SELECT
                CAST(id AS SIGNED) AS TaskId,
                COALESCE(name, '') AS Name,
                CAST(COALESCE(NULLIF(TRIM(progress), ''), '0')
                     AS DECIMAL(18,4)) AS Progress,
                STR_TO_DATE(NULLIF(TRIM(startdate), ''), '%Y-%m-%d')
                    AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(enddate), ''), '%Y-%m-%d')
                    AS EndDate
            FROM tasks
            WHERE projectid = @ProjectCode
              AND CAST(id AS SIGNED) IN @TaskIds
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<TaskDependencySnapshot>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskIds = predecessorTaskIds
                },
                transaction,
                cancellationToken: cancellationToken));

        return rows.AsList();
    }

    public Task<int> UpdateLegacyTaskStatusAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        string status,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE tasks
            SET status = @Status
            WHERE projectid = @ProjectCode
              AND id = @TaskId;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = taskId,
                    Status = status
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<int> UpdateExecutionStateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        long expectedVersion,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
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
                    TaskId = taskId,
                    ExpectedVersion = expectedVersion,
                    ExecutionState = newState.ToString(),
                    ExecutionPhase = newPhase.ToString(),
                    CommandId = commandId.ToString("D"),
                    CommandCode = commandCode,
                    UserId = userId,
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
        TaskExecutionTaskSnapshot task,
        TaskExecutionRecord previousState,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
        long newVersion,
        string userId,
        string source,
        string? comment,
        DateTime performedAtUtc,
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
                comment
            )
            VALUES
            (
                @EventId,
                @CommandId,
                @CorrelationId,
                @ProjectCode,
                @TaskId,
                'StartTask',
                @PreviousState,
                @NewState,
                @PreviousPhase,
                @NewPhase,
                @PreviousProgress,
                @NewProgress,
                @PreviousVersion,
                @NewVersion,
                @UserId,
                @PerformedAtUtc,
                @Source,
                @Comment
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
                    task.TaskId,
                    PreviousState = previousState.State.ToString(),
                    NewState = newState.ToString(),
                    PreviousPhase = previousState.Phase.ToString(),
                    NewPhase = newPhase.ToString(),
                    PreviousProgress = task.Progress,
                    NewProgress = task.Progress,
                    PreviousVersion = previousState.Version,
                    NewVersion = newVersion,
                    UserId = userId,
                    PerformedAtUtc = performedAtUtc,
                    Source = NormalizeSource(source),
                    Comment = NormalizeOptional(comment)
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task InsertOutboxEventAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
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
                'TaskStarted',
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
                    PayloadJson = payloadJson,
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        string status,
        string resultCode,
        string resultMessage,
        string resultJson,
        DateTime completedAtUtc,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskexecutioncommand
            SET
                commandstatus = @Status,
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
                    Status = status,
                    ResultCode = resultCode,
                    ResultMessage = resultMessage,
                    ResultJson = resultJson,
                    CompletedAtUtc = completedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static TaskExecutionState ResolveInitialState(
        TaskExecutionTaskSnapshot task)
    {
        if (task.Progress >= 100m ||
            string.Equals(
                task.Status,
                "Completed",
                StringComparison.OrdinalIgnoreCase))
        {
            return TaskExecutionState.Completed;
        }

        if (task.Progress > 0m ||
            string.Equals(
                task.Status,
                "In Progress",
                StringComparison.OrdinalIgnoreCase))
        {
            return TaskExecutionState.Executing;
        }

        return TaskExecutionState.Prepared;
    }

    private static TaskExecutionPhase ResolvePhase(
        TaskExecutionState state) => state switch
        {
            TaskExecutionState.Draft or TaskExecutionState.Planned =>
                TaskExecutionPhase.Planning,

            TaskExecutionState.Prepared =>
                TaskExecutionPhase.Readiness,

            TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked =>
                TaskExecutionPhase.Delivery,

            TaskExecutionState.Verifying =>
                TaskExecutionPhase.Verification,

            _ =>
                TaskExecutionPhase.Closure
        };

    private static TaskExecutionState ParseState(string value) =>
        Enum.TryParse<TaskExecutionState>(
            value,
            true,
            out var parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Unknown task execution state '{value}'.");

    private static TaskExecutionPhase ParsePhase(string value) =>
        Enum.TryParse<TaskExecutionPhase>(
            value,
            true,
            out var parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Unknown task execution phase '{value}'.");

    private static string NormalizeSource(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? "Unknown"
            : value.Trim()[..Math.Min(value.Trim().Length, 100)];

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();

    private sealed class ExecutionStateRow
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public string StateText { get; init; } = string.Empty;
        public string PhaseText { get; init; } = string.Empty;
        public long Version { get; init; }
        public string LastCommandCode { get; init; } = string.Empty;
        public DateTime LastChangedAtUtc { get; init; }
    }
}