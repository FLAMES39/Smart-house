using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Models;

namespace SmartHouse.Modules.Security.Authentication.Interfaces;

public interface IAuthenticationService
{
    Task<AuthenticationResult> LoginAsync(LoginRequest request,string? ipAddress = null,CancellationToken cancellationToken = default);
    Task<AuthenticationResult> RefreshTokenAsync(string refreshToken,string? ipAddress = null,CancellationToken cancellationToken = default);
    Task CreateUserAsync(AdminCreateUserRequest request,CancellationToken cancellationToken = default);
}