namespace SmartHouse.Modules.Security.Authentication.Models;

public class PasswordResetTokenRecord
{
    public long Id { get; init; }

    public string UserId { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string TokenHash { get; init; } = string.Empty;

    public string DatabaseCode { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public int MaxAttempts { get; init; } = 5;

    public bool HasAttemptsRemaining => AttemptCount < MaxAttempts;
    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public DateTimeOffset? UsedAtUtc { get; init; }

    public string? CreatedByIp { get; init; }

    public bool IsExpired => DateTimeOffset.UtcNow >= ExpiresAtUtc;
    public bool IsUsed => UsedAtUtc.HasValue;
    public bool IsActive => !IsExpired && !IsUsed;
}