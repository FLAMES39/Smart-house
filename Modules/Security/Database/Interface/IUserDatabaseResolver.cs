namespace SmartHouse.Modules.Security.Database.Interface;

public interface IUserDatabaseResolver
{
    Task<string> ResolveCurrentDatabaseCodeAsync(CancellationToken cancellationToken = default);
}