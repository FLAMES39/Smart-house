namespace SmartHouse.Modules.Security.Authentication.Models;

public sealed class PasswordResetTokenResult
{
    public string PlainToken { get; init; } = string.Empty;
    public string TokenHash { get; init; } = string.Empty;
    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public int AttemptCount { get; init; }
    public int MaxAttempts { get; init; } = 5;
    public bool HasAttemptsRemaining => AttemptCount < MaxAttempts;
}