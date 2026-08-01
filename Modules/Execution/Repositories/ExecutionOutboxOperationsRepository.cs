using Dapper;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Execution.Outbox.Constants;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Repositories;

public sealed class ExecutionOutboxOperationsRepository
    : IExecutionOutboxOperationsRepository
{
    private const int MaximumReasonCodeLength = 100;
    private const int MaximumCommentLength = 2000;
    private const int MaximumErrorLength = 4000;
    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionOutboxOperationsRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<ExecutionOutboxOperationResult> RequeueDeadLetterAsync(
        RequeueDeadLetterEventCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var existing = await TryGetCompletedOperationAsync(
                    connection,
                    transaction,
                    command.OperationId,
                    token);

                if (existing is not null)
                    return existing with { WasIdempotentReplay = true };

                var row = await GetEventForUpdateAsync(
                    connection,
                    transaction,
                    command.EventId,
                    token);

                if (row is null)
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.RequeueDeadLetter,
                        ExecutionOutboxOperationResultCodes.EventNotFound,
                        "The outbox event was not found.",
                        null,
                        token);
                }

                if (!string.Equals(
                        row.OutboxStatus,
                        ExecutionOutboxStatuses.DeadLetter,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.RequeueDeadLetter,
                        ExecutionOutboxOperationResultCodes.InvalidState,
                        $"Only a dead-letter event can be requeued. Current status: {row.OutboxStatus}.",
                        row.OutboxStatus,
                        token);
                }

                await InsertStartedOperationAsync(
                    connection,
                    transaction,
                    command,
                    ExecutionOutboxOperationTypes.RequeueDeadLetter,
                    row.OutboxStatus,
                    handlerName: null,
                    token);

                const string eventSql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Retry',
                        availableatutc = UTC_TIMESTAMP(6),
                        processedatutc = NULL,
                        publishedatutc = NULL,
                        deadletteredatutc = NULL,
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = NULL,
                        lasterror = NULL
                    WHERE eventid = @EventId
                      AND outboxstatus = 'DeadLetter';
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        eventSql,
                        new { EventId = command.EventId.ToString("D") },
                        transaction,
                        cancellationToken: token));

                if (affected != 1)
                    throw new DBConcurrencyException("The outbox event changed before it could be requeued.");

                if (command.ResetNonCompletedHandlers)
                {
                    const string handlerSql = """
                        UPDATE taskexecutioneventdelivery
                        SET
                            deliverystatus = 'Retry',
                            lockedby = NULL,
                            locktoken = NULL,
                            lockeduntilutc = NULL,
                            lasterrorcode = NULL,
                            lasterror = NULL,
                            updatedatutc = UTC_TIMESTAMP(6)
                        WHERE eventid = @EventId
                          AND deliverystatus <> 'Completed';
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            handlerSql,
                            new { EventId = command.EventId.ToString("D") },
                            transaction,
                            cancellationToken: token));
                }

                return await CompleteOperationAsync(
                    connection,
                    transaction,
                    command.OperationId,
                    command.EventId,
                    row.OutboxStatus,
                    ExecutionOutboxStatuses.Retry,
                    "The dead-letter event was requeued successfully.",
                    token);
            },
            connectionName: command.DatabaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionOutboxOperationResult> ReplayHandlerAsync(
        ReplayExecutionHandlerCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var existing = await TryGetCompletedOperationAsync(
                    connection,
                    transaction,
                    command.OperationId,
                    token);

                if (existing is not null)
                    return existing with { WasIdempotentReplay = true };

                var row = await GetEventForUpdateAsync(
                    connection,
                    transaction,
                    command.EventId,
                    token);

                if (row is null)
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.ReplayHandler,
                        ExecutionOutboxOperationResultCodes.EventNotFound,
                        "The outbox event was not found.",
                        null,
                        token);
                }

                if (HasActiveLease(row))
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.ReplayHandler,
                        ExecutionOutboxOperationResultCodes.ActiveLease,
                        "The event currently has an active processing lease.",
                        row.OutboxStatus,
                        token);
                }

                var handlerName = command.HandlerName.Trim();

                const string handlerSelectSql = """
                    SELECT
                        deliverystatus AS DeliveryStatus,
                        lockeduntilutc AS LockedUntilUtc
                    FROM taskexecutioneventdelivery
                    WHERE eventid = @EventId
                      AND handlername = @HandlerName
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var handler = await connection.QuerySingleOrDefaultAsync<HandlerRow>(
                    new CommandDefinition(
                        handlerSelectSql,
                        new
                        {
                            EventId = command.EventId.ToString("D"),
                            HandlerName = handlerName
                        },
                        transaction,
                        cancellationToken: token));

                if (handler is null)
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.ReplayHandler,
                        ExecutionOutboxOperationResultCodes.HandlerNotFound,
                        $"Handler delivery '{handlerName}' was not found for the event.",
                        row.OutboxStatus,
                        token);
                }

                if (handler.LockedUntilUtc.HasValue &&
                    EnsureUtc(handler.LockedUntilUtc.Value) > DateTime.UtcNow)
                {
                    return await RecordRejectedAsync(
                        connection,
                        transaction,
                        command,
                        ExecutionOutboxOperationTypes.ReplayHandler,
                        ExecutionOutboxOperationResultCodes.ActiveLease,
                        "The selected handler currently has an active delivery lease.",
                        row.OutboxStatus,
                        token);
                }

                await InsertStartedOperationAsync(
                    connection,
                    transaction,
                    command,
                    ExecutionOutboxOperationTypes.ReplayHandler,
                    row.OutboxStatus,
                    handlerName,
                    token);

                const string resetHandlerSql = """
                    UPDATE taskexecutioneventdelivery
                    SET
                        deliverystatus = 'Retry',
                        completedatutc = NULL,
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = NULL,
                        lasterror = NULL,
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE eventid = @EventId
                      AND handlername = @HandlerName;
                    """;

                var handlerAffected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        resetHandlerSql,
                        new
                        {
                            EventId = command.EventId.ToString("D"),
                            HandlerName = handlerName
                        },
                        transaction,
                        cancellationToken: token));

                if (handlerAffected != 1)
                    throw new DBConcurrencyException("The selected handler delivery changed before replay could be scheduled.");

                const string resetEventSql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Retry',
                        availableatutc = UTC_TIMESTAMP(6),
                        processedatutc = NULL,
                        publishedatutc = NULL,
                        deadletteredatutc = NULL,
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = NULL,
                        lasterror = NULL
                    WHERE eventid = @EventId;
                    """;

                var eventAffected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        resetEventSql,
                        new { EventId = command.EventId.ToString("D") },
                        transaction,
                        cancellationToken: token));

                if (eventAffected != 1)
                    throw new DBConcurrencyException("The outbox event changed before handler replay could be scheduled.");

                return await CompleteOperationAsync(
                    connection,
                    transaction,
                    command.OperationId,
                    command.EventId,
                    row.OutboxStatus,
                    ExecutionOutboxStatuses.Retry,
                    $"Handler '{handlerName}' was scheduled for replay.",
                    token);
            },
            connectionName: command.DatabaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionOutboxOperationResult> IgnoreEventAsync(
        IgnoreExecutionOutboxEventCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var existing = await TryGetCompletedOperationAsync(connection, transaction, command.OperationId, token);
                if (existing is not null)
                    return existing with { WasIdempotentReplay = true };

                var row = await GetEventForUpdateAsync(connection, transaction, command.EventId, token);
                if (row is null)
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.IgnoreEvent,
                        ExecutionOutboxOperationResultCodes.EventNotFound,
                        "The outbox event was not found.", null, token);
                }

                if (string.Equals(row.OutboxStatus, ExecutionOutboxStatuses.Published, StringComparison.OrdinalIgnoreCase))
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.IgnoreEvent,
                        ExecutionOutboxOperationResultCodes.InvalidState,
                        "A published event cannot be ignored.", row.OutboxStatus, token);
                }

                if (string.Equals(row.OutboxStatus, ExecutionOutboxStatuses.Ignored, StringComparison.OrdinalIgnoreCase))
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.IgnoreEvent,
                        ExecutionOutboxOperationResultCodes.AlreadyCompleted,
                        "The event is already ignored.", row.OutboxStatus, token);
                }

                if (HasActiveLease(row))
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.IgnoreEvent,
                        ExecutionOutboxOperationResultCodes.ActiveLease,
                        "The event currently has an active processing lease.", row.OutboxStatus, token);
                }

                await InsertStartedOperationAsync(connection, transaction, command,
                    ExecutionOutboxOperationTypes.IgnoreEvent, row.OutboxStatus, null, token);

                const string sql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Ignored',
                        processedatutc = UTC_TIMESTAMP(6),
                        publishedatutc = NULL,
                        deadletteredatutc = NULL,
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = 'OUTBOX.MANUALLY_IGNORED',
                        lasterror = @Comment
                    WHERE eventid = @EventId;
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(sql, new
                    {
                        EventId = command.EventId.ToString("D"),
                        Comment = Limit(command.Comment, MaximumErrorLength)
                    }, transaction, cancellationToken: token));

                if (affected != 1)
                    throw new DBConcurrencyException("The outbox event changed before it could be ignored.");

                return await CompleteOperationAsync(connection, transaction, command.OperationId,
                    command.EventId, row.OutboxStatus, ExecutionOutboxStatuses.Ignored,
                    "The event was ignored successfully.", token);
            },
            connectionName: command.DatabaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionOutboxOperationResult> ReleaseExpiredLeaseAsync(
        ReleaseExecutionOutboxLeaseCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var existing = await TryGetCompletedOperationAsync(connection, transaction, command.OperationId, token);
                if (existing is not null)
                    return existing with { WasIdempotentReplay = true };

                var row = await GetEventForUpdateAsync(connection, transaction, command.EventId, token);
                if (row is null)
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.ReleaseExpiredLease,
                        ExecutionOutboxOperationResultCodes.EventNotFound,
                        "The outbox event was not found.", null, token);
                }

                if (!string.Equals(row.OutboxStatus, ExecutionOutboxStatuses.Processing, StringComparison.OrdinalIgnoreCase) ||
                    (row.LockedUntilUtc.HasValue && EnsureUtc(row.LockedUntilUtc.Value) > DateTime.UtcNow))
                {
                    return await RecordRejectedAsync(connection, transaction, command,
                        ExecutionOutboxOperationTypes.ReleaseExpiredLease,
                        ExecutionOutboxOperationResultCodes.InvalidState,
                        "Only an expired processing lease can be released.", row.OutboxStatus, token);
                }

                await InsertStartedOperationAsync(connection, transaction, command,
                    ExecutionOutboxOperationTypes.ReleaseExpiredLease, row.OutboxStatus, null, token);

                const string eventSql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Retry',
                        availableatutc = UTC_TIMESTAMP(6),
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = 'OUTBOX.EXPIRED_LEASE_RECOVERED',
                        lasterror = 'An expired event lease was released manually.'
                    WHERE eventid = @EventId
                      AND outboxstatus = 'Processing'
                      AND (lockeduntilutc IS NULL OR lockeduntilutc < UTC_TIMESTAMP(6));
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(eventSql,
                        new { EventId = command.EventId.ToString("D") },
                        transaction, cancellationToken: token));

                if (affected != 1)
                    throw new DBConcurrencyException("The event lease changed before it could be released.");

                const string handlersSql = """
                    UPDATE taskexecutioneventdelivery
                    SET
                        deliverystatus = 'Retry',
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode = 'OUTBOX.EXPIRED_LEASE_RECOVERED',
                        lasterror = 'An expired handler lease was released manually.',
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE eventid = @EventId
                      AND deliverystatus = 'Processing'
                      AND (lockeduntilutc IS NULL OR lockeduntilutc < UTC_TIMESTAMP(6));
                    """;

                await connection.ExecuteAsync(new CommandDefinition(
                    handlersSql, new { EventId = command.EventId.ToString("D") },
                    transaction, cancellationToken: token));

                return await CompleteOperationAsync(connection, transaction, command.OperationId,
                    command.EventId, row.OutboxStatus, ExecutionOutboxStatuses.Retry,
                    "The expired event lease was released and the event was scheduled for retry.", token);
            },
            connectionName: command.DatabaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionOutboxOperationsOverview> GetOverviewAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                SUM(outboxstatus = 'Pending') AS Pending,
                SUM(outboxstatus = 'Processing') AS Processing,
                SUM(outboxstatus = 'Retry') AS Retry,
                SUM(outboxstatus = 'Published') AS Published,
                SUM(outboxstatus = 'DeadLetter') AS DeadLetter,
                SUM(outboxstatus = 'Ignored') AS Ignored,
                MIN(CASE WHEN outboxstatus IN ('Pending','Retry') THEN occurredatutc END) AS OldestActionableEventUtc,
                MIN(CASE WHEN outboxstatus = 'DeadLetter' THEN occurredatutc END) AS OldestDeadLetterUtc,
                SUM(outboxstatus = 'Processing' AND (lockeduntilutc IS NULL OR lockeduntilutc < UTC_TIMESTAMP(6))) AS ExpiredEventLeases,
                (
                    SELECT COUNT(*)
                    FROM taskexecutioneventdelivery
                    WHERE deliverystatus = 'Processing'
                      AND (lockeduntilutc IS NULL OR lockeduntilutc < UTC_TIMESTAMP(6))
                ) AS ExpiredHandlerLeases
            FROM taskexecutionoutbox;
            """;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
                await connection.QuerySingleAsync<ExecutionOutboxOperationsOverview>(
                    new CommandDefinition(sql, transaction: transaction, cancellationToken: token)),
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionOutboxOperationsPage> SearchAsync(
      string databaseCode,
      ExecutionOutboxOperationsFilter filter,
      CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(filter);

        var pageNumber = Math.Max(1, filter.PageNumber);
        var pageSize = Math.Clamp(filter.PageSize, 1, 200);

        var offset = checked(
            (pageNumber - 1) * pageSize);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string countSql = """
                SELECT COUNT(*)
                FROM taskexecutionoutbox o
                WHERE (@Status IS NULL OR o.outboxstatus = @Status)
                  AND (@EventType IS NULL OR o.eventtype = @EventType)
                  AND (@AggregateType IS NULL OR o.aggregatetype = @AggregateType)
                  AND (@AggregateId IS NULL OR o.aggregateid = @AggregateId)
                  AND (@CorrelationId IS NULL OR o.correlationid = @CorrelationId)
                  AND (@ErrorCode IS NULL OR o.lasterrorcode = @ErrorCode)
                  AND (@OccurredFromUtc IS NULL OR o.occurredatutc >= @OccurredFromUtc)
                  AND (@OccurredToUtc IS NULL OR o.occurredatutc <= @OccurredToUtc);
                """;

                const string itemsSql = """
                SELECT
                    o.autonumber AS AutoNumber,
                    o.eventid AS EventId,
                    o.commandid AS CommandId,
                    o.correlationid AS CorrelationId,
                    o.aggregatetype AS AggregateType,
                    o.aggregateid AS AggregateId,
                    o.eventtype AS EventType,
                    o.outboxstatus AS OutboxStatus,
                    o.attemptcount AS AttemptCount,
                    o.occurredatutc AS OccurredAtUtc,
                    o.availableatutc AS AvailableAtUtc,
                    o.lockeduntilutc AS LockedUntilUtc,
                    o.lasterrorcode AS LastErrorCode,
                    o.lasterror AS LastError
                FROM taskexecutionoutbox o
                WHERE (@Status IS NULL OR o.outboxstatus = @Status)
                  AND (@EventType IS NULL OR o.eventtype = @EventType)
                  AND (@AggregateType IS NULL OR o.aggregatetype = @AggregateType)
                  AND (@AggregateId IS NULL OR o.aggregateid = @AggregateId)
                  AND (@CorrelationId IS NULL OR o.correlationid = @CorrelationId)
                  AND (@ErrorCode IS NULL OR o.lasterrorcode = @ErrorCode)
                  AND (@OccurredFromUtc IS NULL OR o.occurredatutc >= @OccurredFromUtc)
                  AND (@OccurredToUtc IS NULL OR o.occurredatutc <= @OccurredToUtc)
                ORDER BY
                    o.autonumber DESC
                LIMIT @Offset, @PageSize;
                """;

                var parameters = new
                {
                    Status =
                        NullIfWhiteSpace(filter.Status),

                    EventType =
                        NullIfWhiteSpace(filter.EventType),

                    AggregateType =
                        NullIfWhiteSpace(filter.AggregateType),

                    AggregateId =
                        NullIfWhiteSpace(filter.AggregateId),

                    CorrelationId =
                        filter.CorrelationId?.ToString("D"),

                    ErrorCode =
                        NullIfWhiteSpace(filter.ErrorCode),

                    OccurredFromUtc =
                        filter.OccurredFromUtc,

                    OccurredToUtc =
                        filter.OccurredToUtc,

                    Offset = offset,
                    PageSize = pageSize
                };

                var total =
                    await connection.ExecuteScalarAsync<long>(
                        new CommandDefinition(
                            countSql,
                            parameters,
                            transaction,
                            cancellationToken: token));

                var items =
                    await connection.QueryAsync<
                        ExecutionOutboxOperationsListItem>(
                        new CommandDefinition(
                            itemsSql,
                            parameters,
                            transaction,
                            cancellationToken: token));

                return new ExecutionOutboxOperationsPage
                {
                    Items = items.ToArray(),
                    PageNumber = pageNumber,
                    PageSize = pageSize,
                    TotalCount = total
                };
            },
            connectionName: databaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }
    public Task<ExecutionOutboxEventDetails?> GetEventAsync(
        string databaseCode,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string eventSql = """
                    SELECT
                        autonumber AS AutoNumber,
                        eventid AS EventId,
                        commandid AS CommandId,
                        correlationid AS CorrelationId,
                        aggregatetype AS AggregateType,
                        aggregateid AS AggregateId,
                        eventtype AS EventType,
                        schemaversion AS SchemaVersion,
                        payloadjson AS PayloadJson,
                        outboxstatus AS OutboxStatus,
                        attemptcount AS AttemptCount,
                        occurredatutc AS OccurredAtUtc,
                        availableatutc AS AvailableAtUtc,
                        lastattemptatutc AS LastAttemptAtUtc,
                        publishedatutc AS PublishedAtUtc,
                        deadletteredatutc AS DeadLetteredAtUtc,
                        lockedby AS LockedBy,
                        lockeduntilutc AS LockedUntilUtc,
                        lasterrorcode AS LastErrorCode,
                        lasterror AS LastError
                    FROM taskexecutionoutbox
                    WHERE eventid = @EventId
                    LIMIT 1;
                    """;

                var details = await connection.QuerySingleOrDefaultAsync<ExecutionOutboxEventDetails>(
                    new CommandDefinition(eventSql,
                        new { EventId = eventId.ToString("D") }, transaction,
                        cancellationToken: token));

                if (details is null)
                    return null;

                const string handlersSql = """
                    SELECT
                        handlername AS HandlerName,
                        deliverystatus AS DeliveryStatus,
                        attemptcount AS AttemptCount,
                        startedatutc AS StartedAtUtc,
                        lastattemptatutc AS LastAttemptAtUtc,
                        completedatutc AS CompletedAtUtc,
                        lockedby AS LockedBy,
                        lockeduntilutc AS LockedUntilUtc,
                        lasterrorcode AS LastErrorCode,
                        lasterror AS LastError
                    FROM taskexecutioneventdelivery
                    WHERE eventid = @EventId
                    ORDER BY handlername;
                    """;

                const string operationsSql = """
                    SELECT
                        operationid AS OperationId,
                        operationtype AS OperationType,
                        operationstatus AS OperationStatus,
                        actoruserid AS ActorUserId,
                        reasoncode AS ReasonCode,
                        comment AS Comment,
                        previousstatus AS PreviousStatus,
                        resultingstatus AS ResultingStatus,
                        errorcode AS ErrorCode,
                        error AS Error,
                        createdatutc AS CreatedAtUtc,
                        completedatutc AS CompletedAtUtc
                    FROM taskexecutionoutboxoperation
                    WHERE eventid = @EventId
                    ORDER BY createdatutc DESC;
                    """;

                var handlers = await connection.QueryAsync<ExecutionHandlerDeliveryDetails>(
                    new CommandDefinition(handlersSql,
                        new { EventId = eventId.ToString("D") }, transaction,
                        cancellationToken: token));

                var operations = await connection.QueryAsync<ExecutionOutboxOperationAuditItem>(
                    new CommandDefinition(operationsSql,
                        new { EventId = eventId.ToString("D") }, transaction,
                        cancellationToken: token));

                return details with
                {
                    HandlerDeliveries = handlers.ToArray(),
                    Operations = operations.ToArray()
                };
            },
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    private static async Task<OutboxRow?> GetEventForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                outboxstatus AS OutboxStatus,
                lockeduntilutc AS LockedUntilUtc
            FROM taskexecutionoutbox
            WHERE eventid = @EventId
            LIMIT 1
            FOR UPDATE;
            """;

        return await connection.QuerySingleOrDefaultAsync<OutboxRow>(
            new CommandDefinition(sql,
                new { EventId = eventId.ToString("D") }, transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task<ExecutionOutboxOperationResult?> TryGetCompletedOperationAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid operationId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                operationid AS OperationId,
                eventid AS EventId,
                resultcode AS ResultCode,
                resultmessage AS Message,
                previousstatus AS PreviousStatus,
                resultingstatus AS CurrentStatus,
                operationstatus = 'Succeeded' AS Succeeded
            FROM taskexecutionoutboxoperation
            WHERE operationid = @OperationId
              AND operationstatus IN ('Succeeded', 'Rejected')
            LIMIT 1;
            """;

        return await connection.QuerySingleOrDefaultAsync<ExecutionOutboxOperationResult>(
            new CommandDefinition(sql,
                new { OperationId = operationId.ToString("D") }, transaction,
                cancellationToken: cancellationToken));
    }

    private static async Task InsertStartedOperationAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ExecutionOutboxOperationCommand command,
        string operationType,
        string? previousStatus,
        string? handlerName,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO taskexecutionoutboxoperation
            (
                operationid, eventid, operationtype, operationstatus,
                handlername, actoruserid, actordisplayname, ipaddress,
                useragent, reasoncode, comment, previousstatus,
                createdatutc, updatedatutc
            )
            VALUES
            (
                @OperationId, @EventId, @OperationType, 'Started',
                @HandlerName, @ActorUserId, @ActorDisplayName, @IpAddress,
                @UserAgent, @ReasonCode, @Comment, @PreviousStatus,
                UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
            );
            """;

        await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            OperationId = command.OperationId.ToString("D"),
            EventId = command.EventId.ToString("D"),
            OperationType = operationType,
            HandlerName = NullIfWhiteSpace(handlerName),
            ActorUserId = Limit(command.Actor.UserId, 150),
            ActorDisplayName = Limit(command.Actor.DisplayName, 250),
            IpAddress = Limit(command.Actor.IpAddress, 100),
            UserAgent = Limit(command.Actor.UserAgent, 500),
            ReasonCode = Limit(command.ReasonCode, MaximumReasonCodeLength),
            Comment = Limit(command.Comment, MaximumCommentLength),
            PreviousStatus = previousStatus
        }, transaction, cancellationToken: cancellationToken));
    }

    private static async Task<ExecutionOutboxOperationResult> CompleteOperationAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid operationId,
        Guid eventId,
        string? previousStatus,
        string currentStatus,
        string message,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE taskexecutionoutboxoperation
            SET
                operationstatus = 'Succeeded',
                resultcode = 'Succeeded',
                resultmessage = @Message,
                resultingstatus = @CurrentStatus,
                completedatutc = UTC_TIMESTAMP(6),
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE operationid = @OperationId
              AND operationstatus = 'Started';
            """;

        var affected = await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            OperationId = operationId.ToString("D"),
            Message = Limit(message, 1000),
            CurrentStatus = currentStatus
        }, transaction, cancellationToken: cancellationToken));

        if (affected != 1)
            throw new DBConcurrencyException("The outbox operation audit record changed unexpectedly.");

        return new ExecutionOutboxOperationResult
        {
            OperationId = operationId,
            EventId = eventId,
            ResultCode = ExecutionOutboxOperationResultCodes.Succeeded,
            Message = message,
            PreviousStatus = previousStatus,
            CurrentStatus = currentStatus,
            Succeeded = true
        };
    }

    private static async Task<ExecutionOutboxOperationResult> RecordRejectedAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ExecutionOutboxOperationCommand command,
        string operationType,
        string resultCode,
        string message,
        string? previousStatus,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO taskexecutionoutboxoperation
            (
                operationid, eventid, operationtype, operationstatus,
                actoruserid, actordisplayname, ipaddress, useragent,
                reasoncode, comment, previousstatus, resultingstatus,
                resultcode, resultmessage, createdatutc, completedatutc,
                updatedatutc
            )
            VALUES
            (
                @OperationId, @EventId, @OperationType, 'Rejected',
                @ActorUserId, @ActorDisplayName, @IpAddress, @UserAgent,
                @ReasonCode, @Comment, @PreviousStatus, @PreviousStatus,
                @ResultCode, @ResultMessage, UTC_TIMESTAMP(6),
                UTC_TIMESTAMP(6), UTC_TIMESTAMP(6)
            );
            """;

        await connection.ExecuteAsync(new CommandDefinition(sql, new
        {
            OperationId = command.OperationId.ToString("D"),
            EventId = command.EventId.ToString("D"),
            OperationType = operationType,
            ActorUserId = Limit(command.Actor.UserId, 150),
            ActorDisplayName = Limit(command.Actor.DisplayName, 250),
            IpAddress = Limit(command.Actor.IpAddress, 100),
            UserAgent = Limit(command.Actor.UserAgent, 500),
            ReasonCode = Limit(command.ReasonCode, MaximumReasonCodeLength),
            Comment = Limit(command.Comment, MaximumCommentLength),
            PreviousStatus = previousStatus,
            ResultCode = resultCode,
            ResultMessage = Limit(message, 1000)
        }, transaction, cancellationToken: cancellationToken));

        return new ExecutionOutboxOperationResult
        {
            OperationId = command.OperationId,
            EventId = command.EventId,
            ResultCode = resultCode,
            Message = message,
            PreviousStatus = previousStatus,
            CurrentStatus = previousStatus,
            Succeeded = false
        };
    }

    private static bool HasActiveLease(OutboxRow row) =>
        string.Equals(row.OutboxStatus, ExecutionOutboxStatuses.Processing, StringComparison.OrdinalIgnoreCase) &&
        row.LockedUntilUtc.HasValue &&
        EnsureUtc(row.LockedUntilUtc.Value) > DateTime.UtcNow;

    private static string? NullIfWhiteSpace(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private static string? Limit(string? value, int maximumLength)
    {
        var normalized = NullIfWhiteSpace(value);
        if (normalized is null || normalized.Length <= maximumLength)
            return normalized;
        return normalized[..maximumLength];
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private sealed record OutboxRow
    {
        public string OutboxStatus { get; init; } = string.Empty;
        public DateTime? LockedUntilUtc { get; init; }
    }

    private sealed record HandlerRow
    {
        public string DeliveryStatus { get; init; } = string.Empty;
        public DateTime? LockedUntilUtc { get; init; }
    }
}
