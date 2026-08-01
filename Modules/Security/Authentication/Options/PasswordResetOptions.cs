namespace SmartHouse.Modules.Security.Authentication.Options;

public sealed class PasswordResetOptions
{
    public const string SectionName = "PasswordReset";
    public int OtpLength { get; set; } = 6;
    public int ExpiryMinutes { get; set; } = 10;
    public int MaxAttempts { get; set; } = 5;
}