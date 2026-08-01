using System.Data;

namespace SmartHouse.Modules.Security.Database.Interface;

public interface IDapperExecutor
{
    Task<int> ExecuteAsync(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default);
    Task<T?> QueryFirstOrDefaultAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default);
    Task<T> QuerySingleAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default);
    Task<IReadOnlyList<T>> QueryAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default);
    Task<T?> ExecuteScalarAsync<T>(string sql,object? parameters = null,string? connectionName = null,IDbTransaction? transaction = null,int? commandTimeout = null,CommandType? commandType = null,CancellationToken cancellationToken = default);
    Task<TResult> ExecuteInTransactionAsync<TResult>(Func<IDbConnection, IDbTransaction, CancellationToken, Task<TResult>> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default);
    Task ExecuteInTransactionAsync(Func<IDbConnection, IDbTransaction, CancellationToken, Task> operation,string? connectionName = null,IsolationLevel isolationLevel = IsolationLevel.ReadCommitted,CancellationToken cancellationToken = default);
}