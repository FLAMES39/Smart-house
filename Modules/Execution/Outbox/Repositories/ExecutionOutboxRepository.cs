using Dapper;
using SmartHouse.Modules.Execution.Outbox.Constants;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Outbox.Repositories;

public sealed class ExecutionOutboxRepository : IExecutionOutboxRepository
{
    private const string DispatcherKey = "main";
    private const int MaximumErrorLength = 4000;

    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionOutboxRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<bool> TryAcquireDispatcherLeaseAsync(
        string databaseCode,
        string workerId,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        ValidateLeaseArguments(
            databaseCode,
            workerId,
            lockToken,
            leaseDuration);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string ensureSql = """
                    INSERT IGNORE INTO taskexecutionoutboxdispatcher
                    (
                        dispatcherkey,
                        createdatutc,
                        updatedatutc
                    )
                    VALUES
                    (
                        @DispatcherKey,
                        UTC_TIMESTAMP(6),
                        UTC_TIMESTAMP(6)
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        ensureSql,
                        new { DispatcherKey },
                        transaction,
                        cancellationToken: token));

                const string acquireSql = """
                    UPDATE taskexecutionoutboxdispatcher
                    SET
                        lockedby = @WorkerId,
                        locktoken = @LockToken,
                        lockeduntilutc =
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL @LeaseSeconds SECOND),
                        heartbeatatutc = UTC_TIMESTAMP(6),
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE dispatcherkey = @DispatcherKey
                      AND
                      (
                          locktoken IS NULL
                          OR lockeduntilutc IS NULL
                          OR lockeduntilutc < UTC_TIMESTAMP(6)
                      );
                    """;

                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        acquireSql,
                        new
                        {
                            DispatcherKey,
                            WorkerId = Limit(workerId, 150),
                            LockToken = lockToken.ToString("D"),
                            LeaseSeconds = ToLeaseSeconds(
                                leaseDuration)
                        },
                        transaction,
                        cancellationToken: token));

                return affected == 1;
            },
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<bool> RenewDispatcherLeaseAsync(
        string databaseCode,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutboxdispatcher
            SET
                lockeduntilutc =
                    DATE_ADD(
                        UTC_TIMESTAMP(6),
                        INTERVAL @LeaseSeconds SECOND),
                heartbeatatutc = UTC_TIMESTAMP(6),
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE dispatcherkey = @DispatcherKey
              AND locktoken = @LockToken;
            """;

        return ExecuteBooleanAsync(
            databaseCode,
            sql,
            new
            {
                DispatcherKey,
                LockToken = lockToken.ToString("D"),
                LeaseSeconds = ToLeaseSeconds(leaseDuration)
            },
            cancellationToken);
    }

    public Task ReleaseDispatcherLeaseAsync(
        string databaseCode,
        Guid lockToken,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutboxdispatcher
            SET
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                heartbeatatutc = UTC_TIMESTAMP(6),
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE dispatcherkey = @DispatcherKey
              AND locktoken = @LockToken;
            """;

        return ExecuteNonQueryAsync(
            databaseCode,
            sql,
            new
            {
                DispatcherKey,
                LockToken = lockToken.ToString("D")
            },
            cancellationToken);
    }

    public async Task<IReadOnlyList<ExecutionOutboxRecord>>
        ClaimBatchAsync(
            string databaseCode,
            string workerId,
            Guid eventLockToken,
            int batchSize,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
    {
        if (batchSize is < 1 or > 500)
        {
            throw new ArgumentOutOfRangeException(
                nameof(batchSize),
                "Batch size must be between 1 and 500.");
        }

        return await _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string selectSql = """
                    SELECT o.autonumber
                    FROM taskexecutionoutbox o
                    WHERE
                    (
                        (
                            o.outboxstatus IN ('Pending', 'Retry')
                            AND o.availableatutc <= UTC_TIMESTAMP(6)
                        )
                        OR
                        (
                            o.outboxstatus = 'Processing'
                            AND
                            (
                                o.lockeduntilutc IS NULL
                                OR o.lockeduntilutc < UTC_TIMESTAMP(6)
                            )
                        )
                    )
                    AND NOT EXISTS
                    (
                        SELECT 1
                        FROM taskexecutionoutbox earlier
                        WHERE earlier.aggregateid = o.aggregateid
                          AND earlier.autonumber < o.autonumber
                          AND earlier.outboxstatus NOT IN
                              ('Published', 'DeadLetter', 'Ignored')
                    )
                    ORDER BY
                        o.availableatutc,
                        o.autonumber
                    LIMIT @BatchSize
                    FOR UPDATE;
                    """;

                var ids = (await connection.QueryAsync<long>(
                        new CommandDefinition(
                            selectSql,
                            new { BatchSize = batchSize },
                            transaction,
                            cancellationToken: token)))
                    .ToArray();

                if (ids.Length == 0)
                    return Array.Empty<ExecutionOutboxRecord>();

                const string claimSql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Processing',
                        attemptcount = attemptcount + 1,
                        lastattemptatutc = UTC_TIMESTAMP(6),
                        lockedby = @WorkerId,
                        locktoken = @LockToken,
                        lockeduntilutc =
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL @LeaseSeconds SECOND),
                        lasterrorcode = NULL,
                        lasterror = NULL
                    WHERE autonumber IN @Ids;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        claimSql,
                        new
                        {
                            Ids = ids,
                            WorkerId = Limit(workerId, 150),
                            LockToken =
                                eventLockToken.ToString("D"),
                            LeaseSeconds =
                                ToLeaseSeconds(leaseDuration)
                        },
                        transaction,
                        cancellationToken: token));

                const string loadSql = """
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
                        occurredatutc AS OccurredAtUtc,
                        availableatutc AS AvailableAtUtc,
                        attemptcount AS AttemptCount,
                        lockedby AS LockedBy,
                        locktoken AS LockToken,
                        lockeduntilutc AS LockedUntilUtc
                    FROM taskexecutionoutbox
                    WHERE locktoken = @LockToken
                      AND outboxstatus = 'Processing'
                    ORDER BY autonumber;
                    """;

                var rows =
                    await connection.QueryAsync<ExecutionOutboxRecord>(
                        new CommandDefinition(
                            loadSql,
                            new
                            {
                                LockToken =
                                    eventLockToken.ToString("D")
                            },
                            transaction,
                            cancellationToken: token));

                return rows
                    .Select(NormalizeUtc)
                    .ToArray();
            },
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<bool> RenewEventLeaseAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutbox
            SET
                lockeduntilutc =
                    DATE_ADD(
                        UTC_TIMESTAMP(6),
                        INTERVAL @LeaseSeconds SECOND)
            WHERE eventid = @EventId
              AND locktoken = @LockToken
              AND outboxstatus = 'Processing';
            """;

        return ExecuteBooleanAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                LockToken = eventLockToken.ToString("D"),
                LeaseSeconds = ToLeaseSeconds(leaseDuration)
            },
            cancellationToken);
    }

    public Task MarkPublishedAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutbox
            SET
                outboxstatus = 'Published',
                processedatutc = UTC_TIMESTAMP(6),
                publishedatutc = UTC_TIMESTAMP(6),
                deadletteredatutc = NULL,
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode = NULL,
                lasterror = NULL
            WHERE eventid = @EventId
              AND locktoken = @LockToken
              AND outboxstatus = 'Processing';
            """;

        return RequireOneRowAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                LockToken = eventLockToken.ToString("D")
            },
            $"Execution outbox lease was lost for event {eventId:D}.",
            cancellationToken);
    }

    public Task ScheduleRetryAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        DateTime availableAtUtc,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutbox
            SET
                outboxstatus = 'Retry',
                availableatutc = @AvailableAtUtc,
                processedatutc = NULL,
                publishedatutc = NULL,
                deadletteredatutc = NULL,
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode = @ErrorCode,
                lasterror = @Error
            WHERE eventid = @EventId
              AND locktoken = @LockToken
              AND outboxstatus = 'Processing';
            """;

        return RequireOneRowAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                LockToken = eventLockToken.ToString("D"),
                AvailableAtUtc = EnsureUtc(availableAtUtc),
                ErrorCode = Limit(errorCode, 100),
                Error = Limit(error, MaximumErrorLength)
            },
            $"Execution outbox retry could not be scheduled for event {eventId:D}.",
            cancellationToken);
    }

    public Task MarkDeadLetterAsync(
        string databaseCode,
        Guid eventId,
        Guid eventLockToken,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutionoutbox
            SET
                outboxstatus = 'DeadLetter',
                processedatutc = UTC_TIMESTAMP(6),
                publishedatutc = NULL,
                deadletteredatutc = UTC_TIMESTAMP(6),
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode = @ErrorCode,
                lasterror = @Error
            WHERE eventid = @EventId
              AND locktoken = @LockToken
              AND outboxstatus = 'Processing';
            """;

        return RequireOneRowAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                LockToken = eventLockToken.ToString("D"),
                ErrorCode = Limit(errorCode, 100),
                Error = Limit(error, MaximumErrorLength)
            },
            $"Execution outbox dead-letter operation failed for event {eventId:D}.",
            cancellationToken);
    }

    public Task<int> RecoverExpiredLeasesAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string outboxSql = """
                    UPDATE taskexecutionoutbox
                    SET
                        outboxstatus = 'Retry',
                        availableatutc = UTC_TIMESTAMP(6),
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode =
                            'OUTBOX.EXPIRED_LEASE_RECOVERED',
                        lasterror =
                            'An expired processing lease was recovered.'
                    WHERE outboxstatus = 'Processing'
                      AND
                      (
                          lockeduntilutc IS NULL
                          OR lockeduntilutc < UTC_TIMESTAMP(6)
                      );
                    """;

                var outboxCount = await connection.ExecuteAsync(
                    new CommandDefinition(
                        outboxSql,
                        transaction: transaction,
                        cancellationToken: token));

                const string handlerSql = """
                    UPDATE taskexecutioneventdelivery
                    SET
                        deliverystatus = 'Retry',
                        lockedby = NULL,
                        locktoken = NULL,
                        lockeduntilutc = NULL,
                        lasterrorcode =
                            'OUTBOX.EXPIRED_LEASE_RECOVERED',
                        lasterror =
                            'An expired handler lease was recovered.',
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE deliverystatus = 'Processing'
                      AND
                      (
                          lockeduntilutc IS NULL
                          OR lockeduntilutc < UTC_TIMESTAMP(6)
                      );
                    """;

                var handlerCount = await connection.ExecuteAsync(
                    new CommandDefinition(
                        handlerSql,
                        transaction: transaction,
                        cancellationToken: token));

                return outboxCount + handlerCount;
            },
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionHandlerDeliveryLease>
        TryAcquireHandlerDeliveryAsync(
            string databaseCode,
            Guid eventId,
            string handlerName,
            string workerId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(handlerName);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string selectSql = """
                    SELECT
                        deliverystatus AS DeliveryStatus,
                        attemptcount AS AttemptCount,
                        lockeduntilutc AS LockedUntilUtc
                    FROM taskexecutioneventdelivery
                    WHERE eventid = @EventId
                      AND handlername = @HandlerName
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var row =
                    await connection.QuerySingleOrDefaultAsync<
                        HandlerDeliveryRow>(
                        new CommandDefinition(
                            selectSql,
                            new
                            {
                                EventId = eventId.ToString("D"),
                                HandlerName =
                                    Limit(handlerName.Trim(), 150)
                            },
                            transaction,
                            cancellationToken: token));

                if (row is not null &&
                    string.Equals(
                        row.DeliveryStatus,
                        ExecutionHandlerDeliveryStatuses.Completed,
                        StringComparison.OrdinalIgnoreCase))
                {
                    return new ExecutionHandlerDeliveryLease
                    {
                        Acquired = false,
                        AlreadyCompleted = true,
                        EventId = eventId,
                        HandlerName = handlerName,
                        AttemptCount = row.AttemptCount
                    };
                }

                if (row is not null &&
                    string.Equals(
                        row.DeliveryStatus,
                        ExecutionHandlerDeliveryStatuses.Processing,
                        StringComparison.OrdinalIgnoreCase) &&
                    row.LockedUntilUtc.HasValue &&
                    EnsureUtc(row.LockedUntilUtc.Value) >
                    DateTime.UtcNow)
                {
                    return new ExecutionHandlerDeliveryLease
                    {
                        Acquired = false,
                        Busy = true,
                        EventId = eventId,
                        HandlerName = handlerName,
                        AttemptCount = row.AttemptCount
                    };
                }

                var handlerLockToken = Guid.NewGuid();

                if (row is null)
                {
                    const string insertSql = """
                        INSERT INTO taskexecutioneventdelivery
                        (
                            eventid,
                            handlername,
                            deliverystatus,
                            attemptcount,
                            lockedby,
                            locktoken,
                            lockeduntilutc,
                            startedatutc,
                            lastattemptatutc,
                            createdatutc,
                            updatedatutc
                        )
                        VALUES
                        (
                            @EventId,
                            @HandlerName,
                            'Processing',
                            1,
                            @WorkerId,
                            @LockToken,
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL @LeaseSeconds SECOND),
                            UTC_TIMESTAMP(6),
                            UTC_TIMESTAMP(6),
                            UTC_TIMESTAMP(6),
                            UTC_TIMESTAMP(6)
                        );
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            insertSql,
                            new
                            {
                                EventId = eventId.ToString("D"),
                                HandlerName =
                                    Limit(handlerName.Trim(), 150),
                                WorkerId = Limit(workerId, 150),
                                LockToken =
                                    handlerLockToken.ToString("D"),
                                LeaseSeconds =
                                    ToLeaseSeconds(leaseDuration)
                            },
                            transaction,
                            cancellationToken: token));

                    return new ExecutionHandlerDeliveryLease
                    {
                        Acquired = true,
                        EventId = eventId,
                        HandlerName = handlerName,
                        LockToken = handlerLockToken,
                        AttemptCount = 1
                    };
                }

                const string updateSql = """
                    UPDATE taskexecutioneventdelivery
                    SET
                        deliverystatus = 'Processing',
                        attemptcount = attemptcount + 1,
                        lockedby = @WorkerId,
                        locktoken = @LockToken,
                        lockeduntilutc =
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL @LeaseSeconds SECOND),
                        startedatutc =
                            COALESCE(
                                startedatutc,
                                UTC_TIMESTAMP(6)),
                        lastattemptatutc = UTC_TIMESTAMP(6),
                        lasterrorcode = NULL,
                        lasterror = NULL,
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE eventid = @EventId
                      AND handlername = @HandlerName;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        updateSql,
                        new
                        {
                            EventId = eventId.ToString("D"),
                            HandlerName =
                                Limit(handlerName.Trim(), 150),
                            WorkerId = Limit(workerId, 150),
                            LockToken =
                                handlerLockToken.ToString("D"),
                            LeaseSeconds =
                                ToLeaseSeconds(leaseDuration)
                        },
                        transaction,
                        cancellationToken: token));

                return new ExecutionHandlerDeliveryLease
                {
                    Acquired = true,
                    EventId = eventId,
                    HandlerName = handlerName,
                    LockToken = handlerLockToken,
                    AttemptCount = row.AttemptCount + 1
                };
            },
            connectionName: databaseCode,
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task MarkHandlerCompletedAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutioneventdelivery
            SET
                deliverystatus = 'Completed',
                completedatutc = UTC_TIMESTAMP(6),
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode = NULL,
                lasterror = NULL,
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE eventid = @EventId
              AND handlername = @HandlerName
              AND locktoken = @LockToken
              AND deliverystatus = 'Processing';
            """;

        return RequireOneRowAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                HandlerName = Limit(handlerName.Trim(), 150),
                LockToken = handlerLockToken.ToString("D")
            },
            $"Handler delivery lease was lost for {handlerName}/{eventId:D}.",
            cancellationToken);
    }

    public Task MarkHandlerFailedAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        bool permanent,
        string errorCode,
        string error,
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE taskexecutioneventdelivery
            SET
                deliverystatus = @DeliveryStatus,
                completedatutc =
                    CASE
                        WHEN @Permanent = 1
                            THEN UTC_TIMESTAMP(6)
                        ELSE NULL
                    END,
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode = @ErrorCode,
                lasterror = @Error,
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE eventid = @EventId
              AND handlername = @HandlerName
              AND locktoken = @LockToken
              AND deliverystatus = 'Processing';
            """;

        return RequireOneRowAsync(
            databaseCode,
            sql,
            new
            {
                EventId = eventId.ToString("D"),
                HandlerName = Limit(handlerName.Trim(), 150),
                LockToken = handlerLockToken.ToString("D"),
                Permanent = permanent ? 1 : 0,
                DeliveryStatus = permanent
                    ? ExecutionHandlerDeliveryStatuses.DeadLetter
                    : ExecutionHandlerDeliveryStatuses.Retry,
                ErrorCode = Limit(errorCode, 100),
                Error = Limit(error, MaximumErrorLength)
            },
            $"Handler failure could not be recorded for {handlerName}/{eventId:D}.",
            cancellationToken);
    }

    private Task<bool> ExecuteBooleanAsync(
        string databaseCode,
        string sql,
        object parameters,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        parameters,
                        transaction,
                        cancellationToken: token));

                return affected == 1;
            },
            connectionName: databaseCode,
            cancellationToken: cancellationToken);
    }

    private Task ExecuteNonQueryAsync(
        string databaseCode,
        string sql,
        object parameters,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        parameters,
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode,
            cancellationToken: cancellationToken);
    }

    private Task RequireOneRowAsync(
        string databaseCode,
        string sql,
        object parameters,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        parameters,
                        transaction,
                        cancellationToken: token));

                if (affected != 1)
                    throw new InvalidOperationException(failureMessage);
            },
            connectionName: databaseCode,
            cancellationToken: cancellationToken);
    }

    private static void ValidateLeaseArguments(
        string databaseCode,
        string workerId,
        Guid lockToken,
        TimeSpan leaseDuration)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

        if (lockToken == Guid.Empty)
            throw new ArgumentException(
                "A valid lock token is required.",
                nameof(lockToken));

        if (leaseDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration));
    }

    private static int ToLeaseSeconds(
        TimeSpan duration) =>
        Math.Clamp(
            (int)Math.Ceiling(duration.TotalSeconds),
            1,
            86400);

    private static string Limit(
        string? value,
        int maximumLength)
    {
        var normalized = value?.Trim() ?? string.Empty;

        return normalized.Length <= maximumLength
            ? normalized
            : normalized[..maximumLength];
    }

    private static DateTime EnsureUtc(
        DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static ExecutionOutboxRecord NormalizeUtc(
        ExecutionOutboxRecord row) =>
        row with
        {
            OccurredAtUtc = EnsureUtc(row.OccurredAtUtc),
            AvailableAtUtc = EnsureUtc(row.AvailableAtUtc),
            LockedUntilUtc = row.LockedUntilUtc.HasValue
                ? EnsureUtc(row.LockedUntilUtc.Value)
                : null
        };

    private sealed class HandlerDeliveryRow
    {
        public string DeliveryStatus { get; init; } = string.Empty;
        public int AttemptCount { get; init; }
        public DateTime? LockedUntilUtc { get; init; }
    }
}
