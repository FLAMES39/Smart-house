using Microsoft.AspNetCore.Components.Authorization;
using System.Security.Claims;

namespace SmartHouse.Modules.Security.Identity.Claims;

public  class CurrentUserService : ICurrentUserService
{
    private readonly AuthenticationStateProvider _authenticationStateProvider;

    public CurrentUserService(AuthenticationStateProvider authenticationStateProvider)
    {
        _authenticationStateProvider = authenticationStateProvider;
    }

    public async Task<CurrentUserContext> GetCurrentUserAsync(CancellationToken cancellationToken = default)
    {
        var authState = await _authenticationStateProvider.GetAuthenticationStateAsync();
        var user = authState.User;

        if (user.Identity?.IsAuthenticated != true)
        {
            return new CurrentUserContext
            {
                IsAuthenticated = false
            };
        }

        return new CurrentUserContext
        {
            IsAuthenticated = true,
            DatabaseCode = GetClaimValue(user, ApplicationClaimTypes.DatabaseCode),
            CompanyCode = GetClaimValue(user, ApplicationClaimTypes.CompanyCode),
            UserId = GetClaimValue(user, ApplicationClaimTypes.UserId),
            UserType = GetClaimValue(user, ApplicationClaimTypes.UserType),
            AppCode = GetClaimValue(user, ApplicationClaimTypes.AppCode),
            Email = GetClaimValue(user, ApplicationClaimTypes.UserEmail),
            Token = GetClaimValue(user, ApplicationClaimTypes.Token)
        };
    }

    private static string GetClaimValue(ClaimsPrincipal user, string claimType)
    {
        return user.FindFirst(claimType)?.Value?.Trim() ?? string.Empty;   
    }
}