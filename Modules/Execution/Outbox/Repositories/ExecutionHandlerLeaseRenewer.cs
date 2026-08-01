using Dapper;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Security.Database.Transactions;

namespace SmartHouse.Modules.Execution.Outbox.Repositories;

public sealed class ExecutionHandlerLeaseRenewer
    : IExecutionHandlerLeaseRenewer
{
    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionHandlerLeaseRenewer(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<bool> RenewAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(handlerName);
        if (eventId == Guid.Empty)
            throw new ArgumentException("A valid event ID is required.", nameof(eventId));
        if (handlerLockToken == Guid.Empty)
            throw new ArgumentException("A valid handler lock token is required.", nameof(handlerLockToken));
        if (leaseDuration <= TimeSpan.Zero)
            throw new ArgumentOutOfRangeException(nameof(leaseDuration));

        const string sql = """
            UPDATE taskexecutioneventdelivery
            SET
                lockeduntilutc = DATE_ADD(
                    UTC_TIMESTAMP(6),
                    INTERVAL @LeaseSeconds SECOND),
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE eventid = @EventId
              AND handlername = @HandlerName
              AND locktoken = @LockToken
              AND deliverystatus = 'Processing';
            """;

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var affected = await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        new
                        {
                            EventId = eventId.ToString("D"),
                            HandlerName = handlerName.Trim(),
                            LockToken = handlerLockToken.ToString("D"),
                            LeaseSeconds = checked((int)Math.Ceiling(leaseDuration.TotalSeconds))
                        },
                        transaction,
                        cancellationToken: token));

                return affected == 1;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }
}
