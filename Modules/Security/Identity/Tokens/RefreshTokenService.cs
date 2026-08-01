using Microsoft.Extensions.Options;
using System.Security.Cryptography;

namespace SmartHouse.Modules.Security.Identity.Tokens;

public class RefreshTokenService : IRefreshTokenService
{
    private const int MinimumTokenSizeBytes = 32;
    private readonly RefreshTokenOptions _options;
    private readonly ILogger<RefreshTokenService> _logger;
    public RefreshTokenService(IOptions<RefreshTokenOptions> options,ILogger<RefreshTokenService> logger)
    {
        _options = options.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        ValidateOptions(_options);
    }

    public RefreshTokenResult GenerateRefreshToken()
    {
        var issuedAt = DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.AddDays(_options.ExpiryDays);
        var plainToken = GenerateSecureToken(_options.TokenSizeBytes);
        var tokenHash = HashRefreshToken(plainToken);
        _logger.LogDebug("Refresh token generated. ExpiresAtUtc: {ExpiresAtUtc}",expiresAt);
        return new RefreshTokenResult
        {
            PlainToken = plainToken,
            TokenHash = tokenHash,
            IssuedAtUtc = issuedAt,
            ExpiresAtUtc = expiresAt
        };
    }

    public string HashRefreshToken(string plainToken)
    {
        if (string.IsNullOrWhiteSpace(plainToken))
            throw new ArgumentException("Refresh token cannot be empty.", nameof(plainToken));

        var tokenBytes = Convert.FromBase64String(plainToken);
        var hashBytes = SHA256.HashData(tokenBytes);
        return Convert.ToBase64String(hashBytes);
    }

    public bool VerifyRefreshToken(string plainToken,string storedTokenHash)
    {
        if (string.IsNullOrWhiteSpace(plainToken))
            return false;

        if (string.IsNullOrWhiteSpace(storedTokenHash))
            return false;

        string computedHash;

        try
        {
            computedHash = HashRefreshToken(plainToken);
        }
        catch
        {
            return false;
        }
        var computedBytes = Convert.FromBase64String(computedHash);
        var storedBytes = Convert.FromBase64String(storedTokenHash);
        return CryptographicOperations.FixedTimeEquals(computedBytes,storedBytes);
    }

    private static string GenerateSecureToken(int tokenSizeBytes)
    {
        var bytes = RandomNumberGenerator.GetBytes(tokenSizeBytes);
        return Convert.ToBase64String(bytes);
    }

    private static void ValidateOptions(RefreshTokenOptions options)
    {
        if (options.TokenSizeBytes < MinimumTokenSizeBytes)
            throw new InvalidOperationException($"Refresh token size must be at least {MinimumTokenSizeBytes} bytes.");
        if (options.ExpiryDays <= 0)
            throw new InvalidOperationException("Refresh token expiry days must be greater than zero.");
    }
}