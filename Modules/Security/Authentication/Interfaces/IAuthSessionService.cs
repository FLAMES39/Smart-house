using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Models;

namespace SmartHouse.Modules.Security.Authentication.Interfaces;

public interface IAuthSessionService
{
    Task<AuthenticationResult> LoginAsync(LoginRequest request,CancellationToken cancellationToken = default);
    Task LogoutAsync(CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default);
}