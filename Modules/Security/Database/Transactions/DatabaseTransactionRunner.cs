using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Database.Interfaces;
using System.Data;
using System.Diagnostics;

namespace SmartHouse.Modules.Security.Database.Transactions;

public sealed class DatabaseTransactionRunner : IDatabaseTransactionRunner
{
    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<DatabaseTransactionRunner> _logger;

    public DatabaseTransactionRunner(
        IDbConnectionFactory connectionFactory,
        ILogger<DatabaseTransactionRunner> logger)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task ExecuteAsync(Func<IDbConnection, IDbTransaction, CancellationToken, Task> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return ExecuteAsync(
            async (connection, transaction, token) =>
            {
                await operation(connection, transaction, token);
                return true;
            },
            connectionName,
            isolationLevel,
            cancellationToken);
    }

    public async Task<TResult> ExecuteAsync<TResult>(Func<IDbConnection, IDbTransaction, CancellationToken, Task<TResult>> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);
        using var connection = await _connectionFactory.CreateOpenConnectionAsync(connectionName,cancellationToken);
        using var transaction = connection.BeginTransaction(isolationLevel);
        var stopwatch = Stopwatch.StartNew();
        try
        {
            var result = await operation(connection, transaction, cancellationToken);

            transaction.Commit();
            stopwatch.Stop();

            _logger.LogDebug(
                "Database transaction committed successfully. ConnectionName: {ConnectionName}. IsolationLevel: {IsolationLevel}. DurationMs: {DurationMs}",
                connectionName ?? "resolved",
                isolationLevel,
                stopwatch.ElapsedMilliseconds);

            return result;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();
            RollbackSafely(transaction);

            _logger.LogError(
                ex,
                "Database transaction failed and was rolled back. ConnectionName: {ConnectionName}. IsolationLevel: {IsolationLevel}. DurationMs: {DurationMs}",
                connectionName ?? "resolved",
                isolationLevel,
                stopwatch.ElapsedMilliseconds);

            throw;
        }
    }

    private static void RollbackSafely(IDbTransaction transaction)
    {
        try
        {
            transaction.Rollback();
        }
        catch
        {
            // Preserve the original exception.
        }
    }
}