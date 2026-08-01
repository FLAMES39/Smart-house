namespace SmartHouse.Modules.Security.Identity.Tokens;

public  class RefreshTokenOptions
{
    public const string SectionName = "RefreshTokens";
    public int TokenSizeBytes { get; set; } = 64;
    public int ExpiryDays { get; set; } = 7;
}