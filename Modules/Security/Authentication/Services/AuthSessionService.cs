using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authentication.Models;
using SmartHouse.Modules.Security.Authentication.State;

namespace SmartHouse.Modules.Security.Authentication.Services;

public sealed class AuthSessionService : IAuthSessionService
{
    private readonly IAuthenticationService _authenticationService;
    private readonly IAuthTokenStorageService _tokenStorage;
    private readonly JwtAuthenticationStateProvider _authenticationStateProvider;
    private readonly ILogger<AuthSessionService> _logger;

    public AuthSessionService(
        IAuthenticationService authenticationService,
        IAuthTokenStorageService tokenStorage,
        JwtAuthenticationStateProvider authenticationStateProvider,
        ILogger<AuthSessionService> logger)
    {
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        _tokenStorage = tokenStorage ?? throw new ArgumentNullException(nameof(tokenStorage));
        _authenticationStateProvider = authenticationStateProvider ?? throw new ArgumentNullException(nameof(authenticationStateProvider));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<AuthenticationResult> LoginAsync(LoginRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        var result = await _authenticationService.LoginAsync(request,cancellationToken: cancellationToken);
        if (!result.Succeeded)
            return result;
        var tokens = new AuthTokenStorageModel
        {
            AccessToken = result.AccessToken,
            RefreshToken = result.RefreshToken,
            AccessTokenExpiresAtUtc = result.AccessTokenExpiresAtUtc,
            RefreshTokenExpiresAtUtc = result.RefreshTokenExpiresAtUtc
        };
        await _authenticationStateProvider.MarkUserAuthenticatedAsync(tokens);
        _logger.LogInformation("User session started. UserId: {UserId}",result.UserId);

        return result;
    }

    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        await _authenticationStateProvider.MarkUserLoggedOutAsync();
        _logger.LogInformation("User session cleared locally.");
    }

    public async Task<AuthenticationResult> RefreshSessionAsync(CancellationToken cancellationToken = default)
    {
        var tokens = await _tokenStorage.GetAsync(cancellationToken);

        if (tokens is null || string.IsNullOrWhiteSpace(tokens.RefreshToken))
            return AuthenticationResult.Failed("No refresh token was found.");

        if (tokens.RefreshTokenExpiresAtUtc <= DateTimeOffset.UtcNow)
        {
            await LogoutAsync(cancellationToken);
            return AuthenticationResult.Failed("Session has expired.");
        }

        var result = await _authenticationService.RefreshTokenAsync(
            tokens.RefreshToken,
            cancellationToken: cancellationToken);

        if (!result.Succeeded)
        {
            await LogoutAsync(cancellationToken);
            return result;
        }

        await _authenticationStateProvider.MarkUserAuthenticatedAsync(
            new AuthTokenStorageModel
            {
                AccessToken = result.AccessToken,
                RefreshToken = result.RefreshToken,
                AccessTokenExpiresAtUtc = result.AccessTokenExpiresAtUtc,
                RefreshTokenExpiresAtUtc = result.RefreshTokenExpiresAtUtc
            });

        return result;
    }
}