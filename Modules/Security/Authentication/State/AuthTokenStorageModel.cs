namespace SmartHouse.Modules.Security.Authentication.State;

public sealed class AuthTokenStorageModel
{
    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTimeOffset AccessTokenExpiresAtUtc { get; init; }
    public DateTimeOffset RefreshTokenExpiresAtUtc { get; init; } 
    public bool HasValidTokens =>!string.IsNullOrWhiteSpace(AccessToken) &&!string.IsNullOrWhiteSpace(RefreshToken);
}