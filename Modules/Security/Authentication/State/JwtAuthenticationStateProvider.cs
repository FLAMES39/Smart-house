using Microsoft.AspNetCore.Components.Authorization;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Security.Identity.Tokens;
using System.Security.Claims;

namespace SmartHouse.Modules.Security.Authentication.State;

public sealed class JwtAuthenticationStateProvider : AuthenticationStateProvider
{
    private static readonly ClaimsPrincipal AnonymousUser = new(new ClaimsIdentity());

    private readonly IAuthTokenStorageService _tokenStorage;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly ILogger<JwtAuthenticationStateProvider> _logger;

    public JwtAuthenticationStateProvider(
        IAuthTokenStorageService tokenStorage,
        IJwtTokenService jwtTokenService,
        ILogger<JwtAuthenticationStateProvider> logger)
    {
        _tokenStorage = tokenStorage ?? throw new ArgumentNullException(nameof(tokenStorage));
        _jwtTokenService = jwtTokenService ?? throw new ArgumentNullException(nameof(jwtTokenService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public override async Task<AuthenticationState> GetAuthenticationStateAsync()
    {
        try
        {
            var tokens = await _tokenStorage.GetAsync();

            if (tokens is null ||
                !tokens.HasValidTokens ||
                tokens.AccessTokenExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                await _tokenStorage.ClearAsync();
                return CreateAnonymousState();
            }

            var principal = CreateAuthenticatedPrincipal(tokens.AccessToken);

            if (principal is null)
            {
                await _tokenStorage.ClearAsync();
                return CreateAnonymousState();
            }

            return new AuthenticationState(principal);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to restore the current authentication state.");

            await _tokenStorage.ClearAsync();

            return CreateAnonymousState();
        }
    }

    public async Task MarkUserAuthenticatedAsync(AuthTokenStorageModel tokens)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        try
        {
            if (!tokens.HasValidTokens ||
                string.IsNullOrWhiteSpace(tokens.AccessToken) ||
                tokens.AccessTokenExpiresAtUtc <= DateTimeOffset.UtcNow)
            {
                await MarkUserLoggedOutAsync();
                return;
            }

            await _tokenStorage.SetAsync(tokens);

            var principal = CreateAuthenticatedPrincipal(tokens.AccessToken);

            if (principal is null)
            {
                await _tokenStorage.ClearAsync();

                NotifyAuthenticationStateChanged(
                    Task.FromResult(CreateAnonymousState()));

                return;
            }

            NotifyAuthenticationStateChanged(
                Task.FromResult(
                    new AuthenticationState(principal)));
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to mark the current user as authenticated.");

            await _tokenStorage.ClearAsync();

            NotifyAuthenticationStateChanged(
                Task.FromResult(CreateAnonymousState()));
        }
    }

    public async Task MarkUserLoggedOutAsync()
    {
        await _tokenStorage.ClearAsync();

        NotifyAuthenticationStateChanged(
            Task.FromResult(CreateAnonymousState()));
    }

    private ClaimsPrincipal? CreateAuthenticatedPrincipal(
        string accessToken)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;

        var principal = _jwtTokenService.ValidateAccessToken(accessToken);

        if (principal?.Identity is not ClaimsIdentity identity ||
            !identity.IsAuthenticated)
        {
            return null;
        }

        foreach (var existingTokenClaim in identity
                     .FindAll(ApplicationClaimTypes.Token)
                     .ToArray())
        {
            identity.RemoveClaim(existingTokenClaim);
        }

        identity.AddClaim(
            new Claim(
                ApplicationClaimTypes.Token,
                accessToken,
                ClaimValueTypes.String));

        return principal;
    }

    private static AuthenticationState CreateAnonymousState()
    {
        return new AuthenticationState(AnonymousUser);
    }
}