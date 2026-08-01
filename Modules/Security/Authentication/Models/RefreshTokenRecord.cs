namespace SmartHouse.Modules.Security.Authentication.Models;

public class RefreshTokenRecord
{
    public long Id { get; init; }
    public string UserId { get; init; } = string.Empty;
    public string TokenHash { get; init; } = string.Empty;
    public string JwtId { get; init; } = string.Empty;
    public string DatabaseCode { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;

    public DateTimeOffset IssuedAtUtc { get; init; }
    public DateTimeOffset ExpiresAtUtc { get; init; }
    public DateTimeOffset? RevokedAtUtc { get; init; }

    public string? ReplacedByTokenHash { get; init; }
    public string? CreatedByIp { get; init; }
    public string? RevokedByIp { get; init; }

    public bool IsExpired => DateTimeOffset.UtcNow >= ExpiresAtUtc;
    public bool IsRevoked => RevokedAtUtc.HasValue;
    public bool IsActive => !IsExpired && !IsRevoked;
}