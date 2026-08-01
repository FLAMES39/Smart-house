using Dapper;
using SmartHouse.Modules.Execution.Governance.Constants;
using SmartHouse.Modules.Execution.Governance.Interfaces;
using SmartHouse.Modules.Execution.Governance.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Governance.Repositories;

public sealed class ExecutionCommandJournalRepository
    : IExecutionCommandJournalRepository
{
    private const int MaximumSourceLength = 100;
    private const int MaximumCommentLength = 2000;
    private const int MaximumResultCodeLength = 100;
    private const int MaximumResultMessageLength = 2000;

    public async Task<BeginExecutionCommandJournalResult> BeginAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        BeginExecutionCommandJournalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(connection);
        ArgumentNullException.ThrowIfNull(transaction);
        ArgumentNullException.ThrowIfNull(request);
        Validate(request);

        var existing = await GetForUpdateAsync(
            connection,
            transaction,
            request.CommandId,
            cancellationToken);

        if (existing is not null)
            return Existing(existing);

        const string insertSql = """
            INSERT IGNORE INTO taskexecutioncommand
            (
                commandid,
                correlationid,
                causationid,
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
                @CausationId,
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

        var inserted = await connection.ExecuteAsync(
            new CommandDefinition(
                insertSql,
                new
                {
                    CommandId = request.CommandId.ToString("D"),
                    CorrelationId = request.CorrelationId.ToString("D"),
                    CausationId = request.CausationId?.ToString("D"),
                    ProjectCode = request.ProjectCode.Trim(),
                    TaskId = request.TaskId.ToString(
                        System.Globalization.CultureInfo.InvariantCulture),
                    CommandCode = request.CommandCode.Trim(),
                    request.ExpectedVersion,
                    RequestedByUserId = request.RequestedByUserId.Trim(),
                    RequestedAtUtc = EnsureUtc(request.RequestedAtUtc),
                    Source = Limit(request.Source.Trim(), MaximumSourceLength),
                    Comment = LimitNullable(request.Comment, MaximumCommentLength),
                    request.RequestJson
                },
                transaction,
                cancellationToken: cancellationToken));

        var stored = await GetForUpdateAsync(
            connection,
            transaction,
            request.CommandId,
            cancellationToken)
            ?? throw new InvalidOperationException(
                $"Execution command journal row {request.CommandId:D} could not be loaded after insertion.");

        return inserted == 1
            ? new BeginExecutionCommandJournalResult
            {
                Status = ExecutionCommandJournalBeginStatus.Started,
                Entry = stored
            }
            : Existing(stored);
    }

    public Task<ExecutionCommandJournalEntry?> GetForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        if (commandId == Guid.Empty)
            throw new ArgumentException("A valid command ID is required.", nameof(commandId));

        const string sql = """
            SELECT
                commandid AS CommandId,
                correlationid AS CorrelationId,
                causationid AS CausationId,
                projectcode AS ProjectCode,
                CAST(taskid AS SIGNED) AS TaskId,
                commandcode AS CommandCode,
                expectedversion AS ExpectedVersion,
                commandstatus AS Status,
                requestedbyuserid AS RequestedByUserId,
                requestedatutc AS RequestedAtUtc,
                completedatutc AS CompletedAtUtc,
                source AS Source,
                comment AS Comment,
                requestjson AS RequestJson,
                resultcode AS ResultCode,
                resultmessage AS ResultMessage,
                resultjson AS ResultJson
            FROM taskexecutioncommand
            WHERE commandid = @CommandId
            LIMIT 1
            FOR UPDATE;
            """;

        return connection.QuerySingleOrDefaultAsync<ExecutionCommandJournalEntry>(
            new CommandDefinition(
                sql,
                new { CommandId = commandId.ToString("D") },
                transaction,
                cancellationToken: cancellationToken));
    }

    public async Task CompleteAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        CompleteExecutionCommandJournalRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if (request.CommandId == Guid.Empty)
            throw new ArgumentException("A valid command ID is required.", nameof(request));
        if (!ExecutionCommandJournalStatuses.Terminal.Contains(request.Status))
            throw new ArgumentException($"Unsupported terminal command status '{request.Status}'.", nameof(request));

        const string sql = """
            UPDATE taskexecutioncommand
            SET
                commandstatus = @Status,
                resultcode = @ResultCode,
                resultmessage = @ResultMessage,
                resultjson = @ResultJson,
                completedatutc = @CompletedAtUtc
            WHERE commandid = @CommandId
              AND commandstatus = 'Processing';
            """;

        var affected = await connection.ExecuteAsync(
            new CommandDefinition(
                sql,
                new
                {
                    CommandId = request.CommandId.ToString("D"),
                    Status = request.Status.Trim(),
                    ResultCode = Limit(request.ResultCode.Trim(), MaximumResultCodeLength),
                    ResultMessage = Limit(request.ResultMessage.Trim(), MaximumResultMessageLength),
                    request.ResultJson,
                    CompletedAtUtc = EnsureUtc(request.CompletedAtUtc)
                },
                transaction,
                cancellationToken: cancellationToken));

        if (affected != 1)
        {
            throw new DBConcurrencyException(
                $"Execution command {request.CommandId:D} was not in Processing state when completion was attempted.");
        }
    }

    private static BeginExecutionCommandJournalResult Existing(
        ExecutionCommandJournalEntry entry)
    {
        var status = entry.Status switch
        {
            var value when value.Equals(
                ExecutionCommandJournalStatuses.Completed,
                StringComparison.OrdinalIgnoreCase) =>
                ExecutionCommandJournalBeginStatus.ExistingCompleted,
            var value when value.Equals(
                ExecutionCommandJournalStatuses.Rejected,
                StringComparison.OrdinalIgnoreCase) =>
                ExecutionCommandJournalBeginStatus.ExistingRejected,
            var value when value.Equals(
                ExecutionCommandJournalStatuses.Failed,
                StringComparison.OrdinalIgnoreCase) =>
                ExecutionCommandJournalBeginStatus.ExistingFailed,
            _ => ExecutionCommandJournalBeginStatus.ExistingProcessing
        };

        return new BeginExecutionCommandJournalResult
        {
            Status = status,
            Entry = entry
        };
    }

    private static void Validate(BeginExecutionCommandJournalRequest request)
    {
        if (request.CommandId == Guid.Empty)
            throw new ArgumentException("CommandId is required.", nameof(request));
        if (request.CorrelationId == Guid.Empty)
            throw new ArgumentException("CorrelationId is required.", nameof(request));
        if (request.TaskId <= 0)
            throw new ArgumentException("TaskId must be greater than zero.", nameof(request));
        if (request.ExpectedVersion <= 0)
            throw new ArgumentException("ExpectedVersion must be greater than zero.", nameof(request));
        ArgumentException.ThrowIfNullOrWhiteSpace(request.ProjectCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.CommandCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.RequestedByUserId);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.Source);
        ArgumentException.ThrowIfNullOrWhiteSpace(request.RequestJson);
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static string Limit(string value, int maximumLength) =>
        value.Length <= maximumLength ? value : value[..maximumLength];

    private static string? LimitNullable(string? value, int maximumLength)
    {
        var normalized = value?.Trim();
        if (string.IsNullOrEmpty(normalized))
            return null;
        return Limit(normalized, maximumLength);
    }
}
