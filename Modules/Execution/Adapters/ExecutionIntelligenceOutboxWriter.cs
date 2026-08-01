using Dapper;
using SmartHouse.Modules.Execution.Intelligence.Integration;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class ExecutionIntelligenceOutboxWriter : IExecutionIntelligenceOutboxWriter
{
    private readonly IDatabaseTransactionRunner _transactions;
    public ExecutionIntelligenceOutboxWriter(IDatabaseTransactionRunner transactions) =>
        _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));

    public Task WriteAsync(ExecutionIntelligenceIntegrationEvent envelope, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(envelope);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.DatabaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.EventType);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.AggregateType);
        ArgumentException.ThrowIfNullOrWhiteSpace(envelope.AggregateId);

        return _transactions.ExecuteAsync(async (connection, transaction, token) =>
        {
            const string sql = """
                INSERT IGNORE INTO taskexecutionoutbox
                (
                    eventid, commandid, correlationid, aggregatetype, aggregateid,
                    eventtype, schemaversion, payloadjson, outboxstatus,
                    occurredatutc, availableatutc
                )
                VALUES
                (
                    @EventId, NULL, @CorrelationId, @AggregateType, @AggregateId,
                    @EventType, 1, @PayloadJson, 'Pending',
                    @OccurredAtUtc, @OccurredAtUtc
                );
                """;
            var affected = await connection.ExecuteAsync(new CommandDefinition(
                sql,
                new
                {
                    EventId = envelope.EventId.ToString("D"),
                    CorrelationId = envelope.CorrelationId.ToString("D"),
                    AggregateType = Limit(envelope.AggregateType, 100),
                    AggregateId = Limit(envelope.AggregateId, 150),
                    EventType = Limit(envelope.EventType, 100),
                    envelope.PayloadJson,
                    OccurredAtUtc = EnsureUtc(envelope.OccurredAtUtc)
                },
                transaction,
                cancellationToken: token));

            if (affected != 1)
            {
                var exists = await connection.ExecuteScalarAsync<int>(new CommandDefinition(
                    "SELECT COUNT(1) FROM taskexecutionoutbox WHERE eventid=@EventId;",
                    new { EventId = envelope.EventId.ToString("D") }, transaction,
                    cancellationToken: token));
                if (exists != 1) throw new InvalidOperationException("The intelligence outbox event was not persisted.");
            }
        }, envelope.DatabaseCode.Trim(), IsolationLevel.ReadCommitted, cancellationToken);
    }

    private static string Limit(string value, int max) => value.Trim().Length <= max ? value.Trim() : value.Trim()[..max];
    private static DateTime EnsureUtc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
}
