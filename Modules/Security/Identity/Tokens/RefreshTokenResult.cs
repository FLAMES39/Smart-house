namespace SmartHouse.Modules.Security.Identity.Tokens;

public  class RefreshTokenResult
{
    public string PlainToken { get; init; } = string.Empty;
    public string TokenHash { get; init; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
}