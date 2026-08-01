using System.Data;

namespace SmartHouse.Modules.Security.Database.Transactions;

public interface IDatabaseTransactionRunner
{
    Task ExecuteAsync(
        Func<IDbConnection, IDbTransaction, CancellationToken, Task> operation,
        string? connectionName = null,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);

    Task<TResult> ExecuteAsync<TResult>(
        Func<IDbConnection, IDbTransaction, CancellationToken, Task<TResult>> operation,
        string? connectionName = null,
        IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,
        CancellationToken cancellationToken = default);
}