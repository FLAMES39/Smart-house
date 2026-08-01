using Microsoft.Extensions.Options;
using MySqlConnector;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Database.Interfaces;
using SmartHouse.Modules.Security.Database.Options;
using System.Data;

namespace SmartHouse.Modules.Security.Database.Service;

public sealed class MariaDbConnectionFactory : IDbConnectionFactory
{
    private readonly DatabaseConnectionOptions _options;
    private readonly IUserDatabaseResolver _userDatabaseResolver;
    private readonly ILogger<MariaDbConnectionFactory> _logger;

    public MariaDbConnectionFactory(
        IOptions<DatabaseConnectionOptions> options,
        IUserDatabaseResolver userDatabaseResolver,
        ILogger<MariaDbConnectionFactory> logger)
    {
        _options = options.Value;
        _userDatabaseResolver = userDatabaseResolver;
        _logger = logger;
    }

    public async Task<IDbConnection> CreateOpenConnectionAsync(
        string? connectionName = null,
        CancellationToken cancellationToken = default)
    {
        var resolvedConnectionName = await ResolveConnectionNameAsync(connectionName, cancellationToken);

        if (!_options.Connections.TryGetValue(resolvedConnectionName, out var connectionString))
            throw new InvalidOperationException($"Database connection '{resolvedConnectionName}' was not configured.");

        if (string.IsNullOrWhiteSpace(connectionString))
            throw new InvalidOperationException($"Database connection '{resolvedConnectionName}' has an empty connection string.");

        var connection = new MySqlConnection(connectionString);

        try
        {
            await connection.OpenAsync(cancellationToken);
            return connection;
        }
        catch (Exception ex)
        {
            await connection.DisposeAsync();

            _logger.LogError(
                ex,
                "Failed to open MariaDB connection for connection name {ConnectionName}.",
                resolvedConnectionName);

            throw;
        }
    }

    private async Task<string> ResolveConnectionNameAsync(
        string? connectionName,
        CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(connectionName))
            return connectionName.Trim();

        try
        {
            return await _userDatabaseResolver.ResolveCurrentDatabaseCodeAsync(cancellationToken);
        }
        catch
        {
            if (!string.IsNullOrWhiteSpace(_options.DefaultConnection))
                return _options.DefaultConnection;

            throw;
        }
    }
}