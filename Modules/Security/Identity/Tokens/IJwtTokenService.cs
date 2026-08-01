using System.Security.Claims;

namespace SmartHouse.Modules.Security.Identity.Tokens;

public interface IJwtTokenService
{
    JwtTokenResult GenerateAccessToken(JwtAuthenticatedUser user);
    ClaimsPrincipal? ValidateAccessToken(string accessToken,bool validateLifetime = true);
}