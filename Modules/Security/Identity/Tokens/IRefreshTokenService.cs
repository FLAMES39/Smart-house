namespace SmartHouse.Modules.Security.Identity.Tokens;

public interface IRefreshTokenService
{
    RefreshTokenResult GenerateRefreshToken();
    string HashRefreshToken(string plainToken);
    bool VerifyRefreshToken(string plainToken,string storedTokenHash);
}