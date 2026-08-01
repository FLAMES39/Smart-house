namespace SmartHouse.Modules.Security.Authentication.Interfaces;

public interface IAuthBootstrapService
{
    Task EnsureDefaultAdminAsync(CancellationToken cancellationToken = default);
}