namespace SmartHouse.Modules.Security.Identity.Tokens;

public  class JwtTokenResult
{
    public string AccessToken { get; init; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public string TokenType { get; init; } = "Bearer";
}