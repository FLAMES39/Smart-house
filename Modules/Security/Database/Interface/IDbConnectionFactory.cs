using System.Data;

namespace SmartHouse.Modules.Security.Database.Interfaces;

public interface IDbConnectionFactory
{
    Task<IDbConnection> CreateOpenConnectionAsync(string? connectionName = null,CancellationToken cancellationToken = default);
}