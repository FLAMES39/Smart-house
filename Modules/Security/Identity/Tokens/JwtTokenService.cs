using Microsoft.Extensions.Options;
using Microsoft.IdentityModel.Tokens;
using SmartHouse.Modules.Security.Identity.Claims;
using System.IdentityModel.Tokens.Jwt;
using System.Security.Claims;
using System.Text;

namespace SmartHouse.Modules.Security.Identity.Tokens;

public sealed class JwtTokenService : IJwtTokenService
{
    private readonly JwtOptions _options;
    private readonly ILogger<JwtTokenService> _logger;
    private readonly JwtSecurityTokenHandler _tokenHandler = new();

    public JwtTokenService(
        IOptions<JwtOptions> options,
        ILogger<JwtTokenService> logger)
    {
        _options = options.Value ?? throw new ArgumentNullException(nameof(options));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ValidateOptions(_options);
    }

    public JwtTokenResult GenerateAccessToken(JwtAuthenticatedUser user)
    {
        ArgumentNullException.ThrowIfNull(user);
        ValidateUser(user);

        var issuedAt = DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.AddMinutes(_options.AccessTokenExpiryMinutes);

        var signingCredentials = new SigningCredentials(
            GetSigningKey(),
            SecurityAlgorithms.HmacSha256);

        var claims = BuildClaims(user, issuedAt);

        var jwt = new JwtSecurityToken(
            issuer: _options.Issuer,
            audience: _options.Audience,
            claims: claims,
            notBefore: issuedAt.UtcDateTime,
            expires: expiresAt.UtcDateTime,
            signingCredentials: signingCredentials);

        var token = _tokenHandler.WriteToken(jwt);

        _logger.LogInformation(
            "JWT access token generated. UserId: {UserId}. DatabaseCode: {DatabaseCode}. ExpiresAtUtc: {ExpiresAtUtc}",
            user.UserId,
            user.DatabaseCode,
            expiresAt);

        return new JwtTokenResult
        {
            AccessToken = token,
            IssuedAtUtc = issuedAt,
            ExpiresAtUtc = expiresAt,
            TokenType = "Bearer"
        };
    }

    public ClaimsPrincipal? ValidateAccessToken(string accessToken,bool validateLifetime = true)
    {
        if (string.IsNullOrWhiteSpace(accessToken))
            return null;

        try
        {
            var validationParameters = CreateTokenValidationParameters(validateLifetime);

            var principal = _tokenHandler.ValidateToken(
                accessToken,
                validationParameters,
                out var validatedToken);

            if (validatedToken is not JwtSecurityToken jwtToken)
                return null;

            if (!string.Equals(
                    jwtToken.Header.Alg,
                    SecurityAlgorithms.HmacSha256,
                    StringComparison.Ordinal))
            {
                _logger.LogWarning("Rejected JWT because signing algorithm was invalid.");
                return null;
            }

            return principal;
        }
        catch (SecurityTokenExpiredException)
        {
            _logger.LogInformation("JWT validation failed because token is expired.");
            return null;
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "JWT validation failed.");
            return null;
        }
    }

    private IReadOnlyList<Claim> BuildClaims(JwtAuthenticatedUser user,DateTimeOffset issuedAt)
    {
        return new List<Claim>
{
        new(
            JwtRegisteredClaimNames.Sub,
            user.UserId),

        new(
            JwtRegisteredClaimNames.Jti,
            Guid.NewGuid().ToString("N")),

        new(
            JwtRegisteredClaimNames.Iat,
            issuedAt.ToUnixTimeSeconds().ToString(),
            ClaimValueTypes.Integer64),

        new(
            ApplicationClaimTypes.UserId,
            user.UserId),

        new(
            ApplicationClaimTypes.UserEmail,
            user.Email),

        new(
            ApplicationClaimTypes.UserType,
            user.UserType),

        new(
            ApplicationClaimTypes.CompanyCode,
            user.CompanyCode),

        new(
            ApplicationClaimTypes.DatabaseCode,
            user.DatabaseCode),

        new(
            ApplicationClaimTypes.AppCode,
            user.AppCode)
    };
    }

    private TokenValidationParameters CreateTokenValidationParameters(bool validateLifetime)
    {
        return new TokenValidationParameters
        {
            ValidateIssuer = true,
            ValidIssuer = _options.Issuer,

            ValidateAudience = true,
            ValidAudience = _options.Audience,

            ValidateIssuerSigningKey = true,
            IssuerSigningKey = GetSigningKey(),

            ValidateLifetime = validateLifetime,
            RequireExpirationTime = true,
            RequireSignedTokens = true,

            ClockSkew = TimeSpan.FromSeconds(_options.ClockSkewSeconds)
        };
    }

    private SymmetricSecurityKey GetSigningKey()
    {
        var keyBytes = Encoding.UTF8.GetBytes(_options.SigningKey);
        return new SymmetricSecurityKey(keyBytes);
    }

    private static void ValidateOptions(JwtOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Issuer))
            throw new InvalidOperationException("JWT issuer is not configured.");

        if (string.IsNullOrWhiteSpace(options.Audience))
            throw new InvalidOperationException("JWT audience is not configured.");

        if (string.IsNullOrWhiteSpace(options.SigningKey))
            throw new InvalidOperationException("JWT signing key is not configured.");

        if (Encoding.UTF8.GetByteCount(options.SigningKey) < 32)
            throw new InvalidOperationException("JWT signing key must be at least 32 bytes.");

        if (options.AccessTokenExpiryMinutes <= 0)
            throw new InvalidOperationException("JWT access token expiry must be greater than zero.");
    }

    private static void ValidateUser(JwtAuthenticatedUser user)
    {
        if (string.IsNullOrWhiteSpace(user.UserId))
            throw new ArgumentException("UserId is required.", nameof(user));

        if (string.IsNullOrWhiteSpace(user.DatabaseCode))
            throw new ArgumentException("DatabaseCode is required.", nameof(user));

        if (string.IsNullOrWhiteSpace(user.CompanyCode))
            throw new ArgumentException("CompanyCode is required.", nameof(user));

        if (string.IsNullOrWhiteSpace(user.UserType))
            throw new ArgumentException("UserType is required.", nameof(user));

        if (string.IsNullOrWhiteSpace(user.AppCode))
            throw new ArgumentException("AppCode is required.", nameof(user));
    }
}