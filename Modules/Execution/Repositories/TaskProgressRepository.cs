using Dapper;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using System.Data;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskProgressRepository : ITaskProgressRepository
{
    public async Task<TaskProgressCommandJournalRecord?> GetCommandForUpdateAsync(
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

        return await connection.QuerySingleOrDefaultAsync<TaskProgressCommandJournalRecord>(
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
                    TaskId = ToDbTaskId(envelope.TaskId),
                    envelope.CommandCode,
                    envelope.ExpectedVersion,
                    envelope.RequestedByUserId,
                    envelope.RequestedAtUtc,
                    Source = NormalizeRequired(envelope.Source, 100),
                    Comment = NormalizeOptional(envelope.Comment, 2000),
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
                    CommandStatus = NormalizeRequired(commandStatus, 30),
                    ResultCode = NormalizeRequired(resultCode, 100),
                    ResultMessage = NormalizeRequired(resultMessage, 2000),
                    ResultJson = resultJson,
                    CompletedAtUtc = completedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<TaskProgressSnapshot?> GetTaskForUpdateAsync(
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
                CAST(COALESCE(NULLIF(TRIM(duration), ''), '0') AS DECIMAL(18,4)) AS Duration,
                STR_TO_DATE(NULLIF(TRIM(startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(enddate), ''), '%Y-%m-%d') AS EndDate,
                COALESCE(notes, '') AS Notes,
                COALESCE(status, '') AS Status
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        return await connection.QuerySingleOrDefaultAsync<TaskProgressSnapshot>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId)
                },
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
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId)
                },
                transaction,
                cancellationToken: cancellationToken));

        return row is null
            ? null
            : new TaskExecutionRecord
            {
                ProjectCode = row.ProjectCode,
                TaskId = row.TaskId,
                State = ParseState(row.StateText),
                Phase = ParsePhase(row.PhaseText),
                Version = row.Version,
                LastCommandCode = row.LastCommandCode,
                LastChangedAtUtc = DateTime.SpecifyKind(
                    row.LastChangedAtUtc,
                    DateTimeKind.Utc)
            };
    }

    public Task<VerificationSubmissionSnapshot?>
        GetCurrentVerificationSubmissionForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int taskId,
            long executionVersion,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                commandid AS SubmissionCommandId,
                previousprogress AS PreviousProgress,
                performedbyuserid AS SubmittedByUserId,
                performedatutc AS SubmittedAtUtc
            FROM taskexecutionhistory
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND commandcode = 'SubmitTaskForVerification'
              AND newversion = @ExecutionVersion
            ORDER BY autonumber DESC
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<VerificationSubmissionSnapshot>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId),
                    ExecutionVersion = executionVersion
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
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId)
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
                new
                {
                    ProjectCode = projectCode,
                    TaskId = taskId
                },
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
                new
                {
                    ProjectCode = projectCode,
                    TaskIds = predecessorTaskIds
                },
                transaction,
                cancellationToken: cancellationToken));

        return rows.AsList();
    }

    public Task<int> UpdateTaskAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        decimal progress,
        decimal work,
        string? notes,
        string status,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE tasks
            SET
                progress = @Progress,
                work = @Work,
                notes = @Notes,
                status = @Status
            WHERE projectid = @ProjectCode
              AND id = @TaskId;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId),
                    Progress = decimal.Round(progress, 4),
                    Work = decimal.Round(work, 4),
                    Notes = NormalizeOptional(notes, 4000),
                    Status = NormalizeRequired(status, 100)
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
        string? verificationStatus,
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
                verificationstatus = @VerificationStatus,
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
                    TaskId = ToDbTaskId(taskId),
                    ExpectedVersion = expectedVersion,
                    ExecutionState = newState.ToString(),
                    ExecutionPhase = newPhase.ToString(),
                    VerificationStatus = NormalizeOptional(verificationStatus, 30),
                    CommandId = commandId.ToString("D"),
                    CommandCode = NormalizeRequired(commandCode, 50),
                    UserId = NormalizeRequired(userId, 50),
                    ChangedAtUtc = changedAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task InsertProgressTimestampAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskProgressSnapshot task,
        decimal newProgress,
        decimal newWork,
        string newStatus,
        decimal projectProgress,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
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

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectId = task.ProjectCode,
                    TaskId = ToDbTaskId(task.TaskId),
                    ParentId = task.ParentTaskId.HasValue
                        ? ToDbTaskId(task.ParentTaskId.Value)
                        : null,
                    Progress = decimal.Round(newProgress, 4),
                    ProjectProgress = decimal.Round(projectProgress, 4),
                    Status = NormalizeRequired(newStatus, 100),
                    Work = decimal.Round(newWork, 4),
                    StartDate = task.StartDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    EndDate = task.EndDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Duration = decimal.Round(task.Duration, 4),
                    Timestamp = occurredAtUtc.ToString(
                        "yyyy-MM-dd HH:mm:ss",
                        CultureInfo.InvariantCulture)
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task InsertExecutionHistoryAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
        string commandCode,
        TaskExecutionState previousState,
        TaskExecutionState newState,
        TaskExecutionPhase previousPhase,
        TaskExecutionPhase newPhase,
        decimal previousProgress,
        decimal newProgress,
        long previousVersion,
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
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId),
                    CommandCode = NormalizeRequired(commandCode, 50),
                    PreviousState = previousState.ToString(),
                    NewState = newState.ToString(),
                    PreviousPhase = previousPhase.ToString(),
                    NewPhase = newPhase.ToString(),
                    PreviousProgress = decimal.Round(previousProgress, 4),
                    NewProgress = decimal.Round(newProgress, 4),
                    PreviousVersion = previousVersion,
                    NewVersion = newVersion,
                    UserId = NormalizeRequired(userId, 50),
                    OccurredAtUtc = occurredAtUtc,
                    Source = NormalizeRequired(source, 100),
                    Comment = NormalizeOptional(comment, 2000),
                    MetadataJson = metadataJson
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
                    EventType = NormalizeRequired(eventType, 150),
                    PayloadJson = payloadJson,
                    OccurredAtUtc = occurredAtUtc
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<TaskHierarchyNode?> GetHierarchyNodeForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                t.projectid AS ProjectCode,
                CAST(t.id AS SIGNED) AS TaskId,
                COALESCE(t.name, '') AS Name,
                CAST(NULLIF(TRIM(t.parentid), '') AS SIGNED) AS ParentTaskId,
                CAST(COALESCE(NULLIF(TRIM(t.progress), ''), '0') AS DECIMAL(18,4)) AS Progress,
                CAST(COALESCE(NULLIF(TRIM(t.work), ''), '0') AS DECIMAL(18,4)) AS Work,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,4)) AS Duration,
                STR_TO_DATE(NULLIF(TRIM(t.startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d') AS EndDate,
                COALESCE(t.status, '') AS Status,
                COALESCE(s.executionstate, 'Prepared') AS ExecutionStateText,
                COALESCE(s.executionphase, 'Readiness') AS ExecutionPhaseText,
                COALESCE(s.version, 1) AS ExecutionVersion
            FROM tasks t
            LEFT JOIN taskexecutionstate s
                ON s.projectcode = t.projectid
               AND s.taskid = t.id
            WHERE t.projectid = @ProjectCode
              AND t.id = @TaskId
            LIMIT 1
            FOR UPDATE;
            """;

        var row = await connection.QuerySingleOrDefaultAsync<HierarchyRow>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId)
                },
                transaction,
                cancellationToken: cancellationToken));

        return row is null ? null : MapHierarchy(row);
    }

    public async Task<IReadOnlyList<TaskHierarchyNode>>
        GetChildHierarchyNodesForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int parentTaskId,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                t.projectid AS ProjectCode,
                CAST(t.id AS SIGNED) AS TaskId,
                COALESCE(t.name, '') AS Name,
                CAST(NULLIF(TRIM(t.parentid), '') AS SIGNED) AS ParentTaskId,
                CAST(COALESCE(NULLIF(TRIM(t.progress), ''), '0') AS DECIMAL(18,4)) AS Progress,
                CAST(COALESCE(NULLIF(TRIM(t.work), ''), '0') AS DECIMAL(18,4)) AS Work,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,4)) AS Duration,
                STR_TO_DATE(NULLIF(TRIM(t.startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d') AS EndDate,
                COALESCE(t.status, '') AS Status,
                COALESCE(s.executionstate, 'Prepared') AS ExecutionStateText,
                COALESCE(s.executionphase, 'Readiness') AS ExecutionPhaseText,
                COALESCE(s.version, 1) AS ExecutionVersion
            FROM tasks t
            LEFT JOIN taskexecutionstate s
                ON s.projectcode = t.projectid
               AND s.taskid = t.id
            WHERE t.projectid = @ProjectCode
              AND t.parentid = @ParentTaskId
            ORDER BY CAST(t.id AS SIGNED), t.id
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<HierarchyRow>(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    ParentTaskId = ToDbTaskId(parentTaskId)
                },
                transaction,
                cancellationToken: cancellationToken));

        return rows.Select(MapHierarchy).ToArray();
    }

    public async Task<IReadOnlyList<TaskHierarchyNode>>
        GetTopLevelHierarchyNodesForUpdateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                t.projectid AS ProjectCode,
                CAST(t.id AS SIGNED) AS TaskId,
                COALESCE(t.name, '') AS Name,
                CAST(NULLIF(TRIM(t.parentid), '') AS SIGNED) AS ParentTaskId,
                CAST(COALESCE(NULLIF(TRIM(t.progress), ''), '0') AS DECIMAL(18,4)) AS Progress,
                CAST(COALESCE(NULLIF(TRIM(t.work), ''), '0') AS DECIMAL(18,4)) AS Work,
                CAST(COALESCE(NULLIF(TRIM(t.duration), ''), '0') AS DECIMAL(18,4)) AS Duration,
                STR_TO_DATE(NULLIF(TRIM(t.startdate), ''), '%Y-%m-%d') AS StartDate,
                STR_TO_DATE(NULLIF(TRIM(t.enddate), ''), '%Y-%m-%d') AS EndDate,
                COALESCE(t.status, '') AS Status,
                COALESCE(s.executionstate, 'Prepared') AS ExecutionStateText,
                COALESCE(s.executionphase, 'Readiness') AS ExecutionPhaseText,
                COALESCE(s.version, 1) AS ExecutionVersion
            FROM tasks t
            LEFT JOIN taskexecutionstate s
                ON s.projectcode = t.projectid
               AND s.taskid = t.id
            WHERE t.projectid = @ProjectCode
              AND (t.parentid IS NULL OR TRIM(t.parentid) = '')
            ORDER BY CAST(t.id AS SIGNED), t.id
            FOR UPDATE;
            """;

        var rows = await connection.QueryAsync<HierarchyRow>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode },
                transaction,
                cancellationToken: cancellationToken));

        return rows.Select(MapHierarchy).ToArray();
    }

    public Task<int> UpdateParentTaskRollupAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        decimal progress,
        decimal work,
        decimal duration,
        DateTime? startDate,
        DateTime? endDate,
        string status,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE tasks
            SET
                progress = @Progress,
                work = @Work,
                duration = @Duration,
                startdate = @StartDate,
                enddate = @EndDate,
                status = @Status
            WHERE projectid = @ProjectCode
              AND id = @TaskId;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = ToDbTaskId(taskId),
                    Progress = decimal.Round(progress, 4),
                    Work = decimal.Round(work, 4),
                    Duration = decimal.Round(duration, 4),
                    StartDate = startDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    EndDate = endDate?.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture),
                    Status = NormalizeRequired(status, 100)
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task<decimal> GetProjectProgressForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                CAST(COALESCE(NULLIF(TRIM(progress), ''), '0') AS DECIMAL(18,4))
            FROM projects
            WHERE projectid = @ProjectCode
            LIMIT 1
            FOR UPDATE;
            """;

        return await connection.ExecuteScalarAsync<decimal>(
            new CommandDefinition(
                sql,
                new { ProjectCode = projectCode },
                transaction,
                cancellationToken: cancellationToken));
    }

    public Task<int> UpdateProjectProgressAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        decimal progress,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE projects
            SET progress = @Progress
            WHERE projectid = @ProjectCode;
            """;

        return connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    Progress = decimal.Round(
                        Math.Clamp(progress, 0m, 100m),
                        4)
                },
                transaction,
                cancellationToken: cancellationToken));
    }

    private static TaskHierarchyNode MapHierarchy(HierarchyRow row) =>
        new()
        {
            ProjectCode = row.ProjectCode,
            TaskId = row.TaskId,
            Name = row.Name,
            ParentTaskId = row.ParentTaskId,
            Progress = row.Progress,
            Work = row.Work,
            Duration = row.Duration,
            StartDate = row.StartDate,
            EndDate = row.EndDate,
            Status = row.Status,
            ExecutionState = ParseState(row.ExecutionStateText),
            ExecutionPhase = ParsePhase(row.ExecutionPhaseText),
            ExecutionVersion = row.ExecutionVersion
        };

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

    private static string ToDbTaskId(int taskId) =>
        taskId.ToString(CultureInfo.InvariantCulture);

    private static string NormalizeRequired(string? value, int maximumLength)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
            throw new ArgumentException("A required database value is missing.");

        return normalized.Length <= maximumLength
            ? normalized
            : normalized[..maximumLength];
    }

    private static string? NormalizeOptional(string? value, int maximumLength)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
            return null;

        return normalized.Length <= maximumLength
            ? normalized
            : normalized[..maximumLength];
    }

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

    private sealed class HierarchyRow
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public string Name { get; init; } = string.Empty;
        public int? ParentTaskId { get; init; }
        public decimal Progress { get; init; }
        public decimal Work { get; init; }
        public decimal Duration { get; init; }
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        public string Status { get; init; } = string.Empty;
        public string ExecutionStateText { get; init; } = string.Empty;
        public string ExecutionPhaseText { get; init; } = string.Empty;
        public long ExecutionVersion { get; init; }
    }
}
