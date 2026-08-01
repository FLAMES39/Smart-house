using Dapper;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Database.Interfaces;
using System.Data;
using System.Diagnostics;

namespace SmartHouse.Modules.Security.Database.Service;

public sealed class DapperExecutor : IDapperExecutor
{
    private const int DefaultCommandTimeoutSeconds = 60;

    private readonly IDbConnectionFactory _connectionFactory;
    private readonly ILogger<DapperExecutor> _logger;

    public DapperExecutor(
        IDbConnectionFactory connectionFactory,
        ILogger<DapperExecutor> logger)
    {
        _connectionFactory = connectionFactory ?? throw new ArgumentNullException(nameof(connectionFactory));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<int> ExecuteAsync(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default)
    {
        return ExecuteWithConnectionAsync(
            sql,
            parameters,
            connectionName,
            transaction,
            commandTimeout,
            commandType,
            cancellationToken,
            static (connection, command) => connection.ExecuteAsync(command));
    }

    public Task<T?> QueryFirstOrDefaultAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default)
    {
        return ExecuteWithConnectionAsync(
            sql,
            parameters,
            connectionName,
            transaction,
            commandTimeout,
            commandType,
            cancellationToken,
            static (connection, command) => connection.QueryFirstOrDefaultAsync<T>(command));
    }

    public Task<T> QuerySingleAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default)
    {
        return ExecuteWithConnectionAsync(
            sql,
            parameters,
            connectionName,
            transaction,
            commandTimeout,
            commandType,
            cancellationToken,
            static (connection, command) => connection.QuerySingleAsync<T>(command));
    }

    public Task<IReadOnlyList<T>> QueryAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default)
    {
        return ExecuteWithConnectionAsync<IReadOnlyList<T>>(
            sql,
            parameters,
            connectionName,
            transaction,
            commandTimeout,
            commandType,
            cancellationToken,
            async static (connection, command) =>
            {
                var rows = await connection.QueryAsync<T>(command);
                return rows.AsList();
            });
    }

    public Task<T?> ExecuteScalarAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default)
    {
        return ExecuteWithConnectionAsync(
            sql,
            parameters,
            connectionName,
            transaction,
            commandTimeout,
            commandType,
            cancellationToken,
            static (connection, command) => connection.ExecuteScalarAsync<T>(command));
    }

    public async Task<TResult> ExecuteInTransactionAsync<TResult>(Func<IDbConnection, IDbTransaction, CancellationToken, Task<TResult>> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        using var connection = await _connectionFactory.CreateOpenConnectionAsync(connectionName, cancellationToken);
        using var transaction = connection.BeginTransaction(isolationLevel);

        var stopwatch = Stopwatch.StartNew();

        try
        {
            var result = await operation(connection, transaction, cancellationToken);

            transaction.Commit();
            stopwatch.Stop();

            _logger.LogDebug(
                "Database transaction committed. ConnectionName: {ConnectionName}. IsolationLevel: {IsolationLevel}. DurationMs: {DurationMs}",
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

    public Task ExecuteInTransactionAsync(Func<IDbConnection, IDbTransaction, CancellationToken, Task> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(operation);

        return ExecuteInTransactionAsync(
            async (connection, transaction, token) =>
            {
                await operation(connection, transaction, token);
                return true;
            },
            connectionName,
            isolationLevel,
            cancellationToken);
    }

    private async Task<TResult> ExecuteWithConnectionAsync<TResult>(string sql,object? parameters,string? connectionName,IDbTransaction? transaction,int? commandTimeout,CommandType? commandType,CancellationToken cancellationToken,Func<IDbConnection, CommandDefinition, Task<TResult>> operation)
    {
        ValidateSql(sql);
        ArgumentNullException.ThrowIfNull(operation);

        var timeout = commandTimeout ?? DefaultCommandTimeoutSeconds;
        var stopwatch = Stopwatch.StartNew();

        if (transaction?.Connection is not null)
        {
            var command = CreateCommand(
                sql,
                parameters,
                transaction,
                timeout,
                commandType,
                cancellationToken);

            try
            {
                var result = await operation(transaction.Connection, command);
                stopwatch.Stop();

                _logger.LogDebug(
                    "Dapper command executed inside transaction. DurationMs: {DurationMs}. CommandType: {CommandType}. SqlHash: {SqlHash}",
                    stopwatch.ElapsedMilliseconds,
                    commandType?.ToString() ?? "Text",
                    ComputeSqlHash(sql));

                return result;
            }
            catch (Exception ex)
            {
                stopwatch.Stop();

                _logger.LogError(
                    ex,
                    "Dapper command failed inside transaction. DurationMs: {DurationMs}. CommandType: {CommandType}. SqlHash: {SqlHash}",
                    stopwatch.ElapsedMilliseconds,
                    commandType?.ToString() ?? "Text",
                    ComputeSqlHash(sql));

                throw;
            }
        }

        using var connection = await _connectionFactory.CreateOpenConnectionAsync(connectionName, cancellationToken);

        var nonTransactionalCommand = CreateCommand(
            sql,
            parameters,
            transaction: null,
            timeout,
            commandType,
            cancellationToken);

        try
        {
            var result = await operation(connection, nonTransactionalCommand);
            stopwatch.Stop();

            _logger.LogDebug(
                "Dapper command executed. ConnectionName: {ConnectionName}. DurationMs: {DurationMs}. CommandType: {CommandType}. SqlHash: {SqlHash}",
                connectionName ?? "resolved",
                stopwatch.ElapsedMilliseconds,
                commandType?.ToString() ?? "Text",
                ComputeSqlHash(sql));

            return result;
        }
        catch (Exception ex)
        {
            stopwatch.Stop();

            _logger.LogError(
                ex,
                "Dapper command failed. ConnectionName: {ConnectionName}. DurationMs: {DurationMs}. CommandType: {CommandType}. SqlHash: {SqlHash}",
                connectionName ?? "resolved",
                stopwatch.ElapsedMilliseconds,
                commandType?.ToString() ?? "Text",
                ComputeSqlHash(sql));

            throw;
        }
    }

    private static CommandDefinition CreateCommand(string sql,object? parameters,IDbTransaction? transaction,int commandTimeout,CommandType? commandType,CancellationToken cancellationToken)
    {
        return new CommandDefinition(
            commandText: sql,
            parameters: parameters,
            transaction: transaction,
            commandTimeout: commandTimeout,
            commandType: commandType,
            flags: CommandFlags.Buffered,
            cancellationToken: cancellationToken);
    }

    private static void ValidateSql(string sql)
    {
        if (string.IsNullOrWhiteSpace(sql))
            throw new ArgumentException("SQL command cannot be null, empty, or whitespace.", nameof(sql));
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

    private static int ComputeSqlHash(string sql)
    {
        return StringComparer.Ordinal.GetHashCode(sql);
    }
}