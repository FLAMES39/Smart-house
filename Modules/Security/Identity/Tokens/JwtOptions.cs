namespace SmartHouse.Modules.Security.Identity.Tokens;

public  class JwtOptions
{
    public const string SectionName = "Jwt";

    public string Issuer { get; set; } = string.Empty;
    public string Audience { get; set; } = string.Empty;
    public string SigningKey { get; set; } = string.Empty;

    public int AccessTokenExpiryMinutes { get; set; } = 30;
    public int ClockSkewSeconds { get; set; } = 30;
}