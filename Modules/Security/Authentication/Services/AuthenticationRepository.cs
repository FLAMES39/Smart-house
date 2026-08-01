using Org.BouncyCastle.Asn1.Ocsp;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authentication.Models;
using SmartHouse.Modules.Security.Database.Interface;
using System.Data;

namespace SmartHouse.Modules.Security.Authentication.Services;

public sealed class AuthenticationRepository : IAuthenticationRepository
{
    private readonly IDapperExecutor _db;
    private readonly ILogger<AuthenticationRepository> _logger;
    public AuthenticationRepository(
        IDapperExecutor db,
        ILogger<AuthenticationRepository> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ApplicationUser?> FindUserByUserNameOrEmailAsync(string userNameOrEmail,string appCode,CancellationToken cancellationToken = default)
    {
        var normalizedUserNameOrEmail = NormalizeRequired(userNameOrEmail, nameof(userNameOrEmail));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));

        const string sql = """
            SELECT
                userid AS UserId,
                username AS UserName,
                email AS Email,
                fullname AS FullName,
                passwordhash AS PasswordHash,
                compcode AS CompanyCode,
                databasecode AS DatabaseCode,
                usertype AS UserType,
                appcode AS AppCode,
                isactive AS IsActive,
                islocked AS IsLocked,
                failedloginattempts AS FailedLoginAttempts,
                lockoutendutc AS LockoutEndUtc,
                lastloginutc AS LastLoginUtc,
                createdatutc AS CreatedAtUtc
            FROM users
            WHERE appcode = @AppCode
              AND (
                    LOWER(username) = LOWER(@UserNameOrEmail)
                    OR LOWER(email) = LOWER(@UserNameOrEmail)
                  )
            LIMIT 1;
            """;

        return _db.QueryFirstOrDefaultAsync<ApplicationUser>(
            sql,
            new
            {
                UserNameOrEmail = normalizedUserNameOrEmail,
                AppCode = normalizedAppCode
            },
            cancellationToken: cancellationToken);
    }

    public Task<ApplicationUser?> FindUserByIdAsync(string userId,string appCode,CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeRequired(userId, nameof(userId));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));

        var sql = """
            SELECT
                userid AS UserId,
                username AS UserName,
                email AS Email,
                fullname AS FullName,
                passwordhash AS PasswordHash,
                compcode AS CompanyCode,
                databasecode AS DatabaseCode,
                usertype AS UserType,
                appcode AS AppCode,
                isactive AS IsActive,
                islocked AS IsLocked,
                failedloginattempts AS FailedLoginAttempts,
                lockoutendutc AS LockoutEndUtc,
                lastloginutc AS LastLoginUtc,
                createdatutc AS CreatedAtUtc
            FROM users
            WHERE userid = @UserId
              AND appcode = @AppCode
            LIMIT 1;
            """;

        return _db.QueryFirstOrDefaultAsync<ApplicationUser>(
            sql,
            new
            {
                UserId = normalizedUserId,
                AppCode = normalizedAppCode
            },
            cancellationToken: cancellationToken);
    }

    public async Task<bool> UserExistsAsync(string userId,string email,string appCode,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeRequired(userId, nameof(userId));
        var normalizedEmail = NormalizeRequired(email, nameof(email));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));

        var sql = """
            SELECT COUNT(1)
            FROM users
            WHERE appcode = @AppCode
              AND (
                    userid = @UserId
                    OR LOWER(email) = LOWER(@Email)
                  );
            """;

        var count = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                UserId = normalizedUserId,
                Email = normalizedEmail,
                AppCode = normalizedAppCode
            },
            transaction: transaction,
            cancellationToken: cancellationToken);

        return count > 0;
    }

    public Task CreateUserAsync(CreateUserCommand command,string passwordHash,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        ValidateCreateUserCommand(command);
        var normalizedPasswordHash = NormalizeRequired(passwordHash, nameof(passwordHash));

        var sql = """
            INSERT INTO users
            (
                userid,
                username,
                tel,
                email,
                fullname,
                passwordhash,
                compcode,
                databasecode,
                usertype,
                appcode,
                isactive,
                islocked,
                failedloginattempts,
                requirepasswordsetup,
                createdby,
                createdatutc
            )
            VALUES
            (
                @UserId,
                @UserName,
                @Tel,
                @Email,
                @FullName,
                @PasswordHash,
                @CompanyCode,
                @DatabaseCode,
                @UserType,
                @AppCode,
                @IsActive,
                0,
                0,
                @RequirePasswordSetup,
                @CreatedByUserId,
                UTC_TIMESTAMP()
            );
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = command.UserId.Trim(),
                UserName = command.UserId.Trim(),
                Email = command.Email.Trim(),
                Tel = command.tel.Trim(),
                FullName = command.FullName.Trim(),
                PasswordHash = normalizedPasswordHash,
                CompanyCode = command.CompanyCode.Trim(),
                DatabaseCode = command.DatabaseCode.Trim(),
                UserType = command.UserType.Trim(),
                AppCode = command.AppCode.Trim(),
                command.IsActive,
                command.RequirePasswordSetup,
                CreatedByUserId = command.CreatedByUserId.Trim()
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task UpdateSuccessfulLoginAsync(string userId,string appCode,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeRequired(userId, nameof(userId));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));

        const string sql = """
            UPDATE users
            SET
                failedloginattempts = 0,
                islocked = 0,
                lockoutendutc = NULL,
                lastloginutc = UTC_TIMESTAMP()
            WHERE userid = @UserId
              AND appcode = @AppCode;
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = normalizedUserId,
                AppCode = normalizedAppCode
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task IncrementFailedLoginAsync(string userId,string appCode,int failedAttempts,DateTime? lockoutEndUtc,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeRequired(userId, nameof(userId));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));

        if (failedAttempts < 0)
            throw new ArgumentOutOfRangeException(nameof(failedAttempts), "Failed login attempts cannot be negative.");

        var sql = """
            UPDATE users
            SET
                failedloginattempts = @FailedAttempts,
                islocked = CASE WHEN @LockoutEndUtc IS NULL THEN 0 ELSE 1 END,
                lockoutendutc = @LockoutEndUtc
            WHERE userid = @UserId
              AND appcode = @AppCode;
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = normalizedUserId,
                AppCode = normalizedAppCode,
                FailedAttempts = failedAttempts,
                LockoutEndUtc = lockoutEndUtc
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task StoreRefreshTokenAsync(RefreshTokenRecord token,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        ValidateRefreshTokenRecord(token);

        var sql = """
            INSERT INTO apprefreshtokens
            (
                userid,
                tokenhash,
                jwtid,
                databasecode,
                appcode,
                issuedatutc,
                expiresatutc,
                createdbyip
            )
            VALUES
            (
                @UserId,
                @TokenHash,
                @JwtId,
                @DatabaseCode,
                @AppCode,
                @IssuedAtUtc,
                @ExpiresAtUtc,
                @CreatedByIp
            );
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = token.UserId.Trim(),
                TokenHash = token.TokenHash.Trim(),
                JwtId = token.JwtId.Trim(),
                DatabaseCode = token.DatabaseCode.Trim(),
                AppCode = token.AppCode.Trim(),
                token.IssuedAtUtc,
                token.ExpiresAtUtc,
                CreatedByIp = NormalizeOptional(token.CreatedByIp)
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task<RefreshTokenRecord?> FindRefreshTokenAsync(string tokenHash,CancellationToken cancellationToken = default)
    {
        var normalizedTokenHash = NormalizeRequired(tokenHash, nameof(tokenHash));

        var sql = """
            SELECT
                id AS Id,
                userid AS UserId,
                tokenhash AS TokenHash,
                jwtid AS JwtId,
                databasecode AS DatabaseCode,
                appcode AS AppCode,
                issuedatutc AS IssuedAtUtc,
                expiresatutc AS ExpiresAtUtc,
                revokedatutc AS RevokedAtUtc,
                replacedbytokenhash AS ReplacedByTokenHash,
                createdbyip AS CreatedByIp,
                revokedbyip AS RevokedByIp
            FROM apprefreshtokens
            WHERE tokenhash = @TokenHash
            LIMIT 1;
            """;

        return _db.QueryFirstOrDefaultAsync<RefreshTokenRecord>(
            sql,
            new { TokenHash = normalizedTokenHash },
            cancellationToken: cancellationToken);
    }

    public Task RevokeRefreshTokenAsync(long tokenId,string? replacedByTokenHash,string? revokedByIp,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        if (tokenId <= 0)
            throw new ArgumentOutOfRangeException(nameof(tokenId), "Token ID must be greater than zero.");

        var sql = """
            UPDATE apprefreshtokens
            SET
                revokedatutc = UTC_TIMESTAMP(),
                replacedbytokenhash = @ReplacedByTokenHash,
                revokedbyip = @RevokedByIp
            WHERE id = @TokenId
              AND revokedatutc IS NULL;
            """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                TokenId = tokenId,
                ReplacedByTokenHash = NormalizeOptional(replacedByTokenHash),
                RevokedByIp = NormalizeOptional(revokedByIp)
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }
    public Task StorePasswordResetTokenAsync(PasswordResetTokenRecord token,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(token);
        ValidatePasswordResetTokenRecord(token);

        var sql = """
        INSERT INTO app_password_reset_tokens
        (
            userid,
            email,
            tokenhash,
            databasecode,
            appcode,
            attemptcount,
            maxattempts,
            issuedatutc,
            expiresatutc,
            createdbyip

        )
        VALUES
        (
            @UserId,
            @Email,
            @TokenHash,
            @DatabaseCode,
            @AppCode,
            @AttemptCount,
            @MaxAttempts,
            @IssuedAtUtc,
            @ExpiresAtUtc,
            @CreatedByIp
        );
        """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = token.UserId.Trim(),
                Email = token.Email.Trim(),
                TokenHash = token.TokenHash.Trim(),
                DatabaseCode = token.DatabaseCode.Trim(),
                AppCode = token.AppCode.Trim(),
                AttemptCount = token.AttemptCount,
                MaxAttempts = token.MaxAttempts,
                token.IssuedAtUtc,
                token.ExpiresAtUtc,
                CreatedByIp = NormalizeOptional(token.CreatedByIp)
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task<PasswordResetTokenRecord?> FindPasswordResetTokenAsync(string tokenHash,CancellationToken cancellationToken = default)
    {
        var normalizedTokenHash = NormalizeRequired(tokenHash, nameof(tokenHash));

       var sql = """
        SELECT
            id AS Id,
            userid AS UserId,
            email AS Email,
            tokenhash AS TokenHash,
            databasecode AS DatabaseCode,
            appcode AS AppCode,
            attemptcount AS AttemptCount,
            maxattempts AS MaxAttempts,
            issuedatutc AS IssuedAtUtc,
            expiresatutc AS ExpiresAtUtc,
            usedatutc AS UsedAtUtc,
            createdbyip AS CreatedByIp
        FROM app_password_reset_tokens
        WHERE tokenhash = @TokenHash
        LIMIT 1;
        """;

        return _db.QueryFirstOrDefaultAsync<PasswordResetTokenRecord>(
            sql,
            new { TokenHash = normalizedTokenHash },
            cancellationToken: cancellationToken);
    }

    public Task MarkPasswordResetTokenUsedAsync(
        long tokenId,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default)
    {
        if (tokenId <= 0)
            throw new ArgumentOutOfRangeException(nameof(tokenId), "Token ID must be greater than zero.");

        var  sql = """
        UPDATE app_password_reset_tokens
        SET usedatutc = UTC_TIMESTAMP()
        WHERE id = @TokenId
          AND usedatutc IS NULL;
        """;

        return _db.ExecuteAsync(
            sql,
            new { TokenId = tokenId },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    public Task UpdatePasswordHashAsync(string userId,string appCode,string passwordHash,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeRequired(userId, nameof(userId));
        var normalizedAppCode = NormalizeRequired(appCode, nameof(appCode));
        var normalizedPasswordHash = NormalizeRequired(passwordHash, nameof(passwordHash));

        const string sql = """
        UPDATE users
        SET
            passwordhash = @PasswordHash,
            requirepasswordsetup = 0,
            failedloginattempts = 0,
            islocked = 0,
            lockoutendutc = NULL,
            updatedatutc = UTC_TIMESTAMP()
        WHERE userid = @UserId
          AND appcode = @AppCode;
        """;

        return _db.ExecuteAsync(
            sql,
            new
            {
                UserId = normalizedUserId,
                AppCode = normalizedAppCode,
                PasswordHash = normalizedPasswordHash
            },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }

    private static void ValidatePasswordResetTokenRecord(PasswordResetTokenRecord token)
    {
        NormalizeRequired(token.UserId, nameof(token.UserId));
        NormalizeRequired(token.Email, nameof(token.Email));
        NormalizeRequired(token.TokenHash, nameof(token.TokenHash));
        NormalizeRequired(token.DatabaseCode, nameof(token.DatabaseCode));
        NormalizeRequired(token.AppCode, nameof(token.AppCode));

        if (token.ExpiresAtUtc <= token.IssuedAtUtc)
            throw new ArgumentException("Password reset token expiry must be later than issued time.", nameof(token));

        if (token.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new ArgumentException("Password reset token cannot be stored after it has already expired.", nameof(token));
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} cannot be null, empty, or whitespace.", parameterName);

        return value.Trim();
    }
    public Task IncrementPasswordResetAttemptAsync(long tokenId,IDbTransaction? transaction = null,CancellationToken cancellationToken = default)
    {
        if (tokenId <= 0)
            throw new ArgumentOutOfRangeException(nameof(tokenId), "Token ID must be greater than zero.");

        const string sql = """
        UPDATE app_password_reset_tokens
        SET attemptcount = attemptcount + 1
        WHERE id = @TokenId
          AND usedatutc IS NULL;
        """;

        return _db.ExecuteAsync(
            sql,
            new { TokenId = tokenId },
            transaction: transaction,
            cancellationToken: cancellationToken);
    }
    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static void ValidateCreateUserCommand(CreateUserCommand command)
    {
        NormalizeRequired(command.UserId, nameof(command.UserId));
        NormalizeRequired(command.Email, nameof(command.Email));
        NormalizeRequired(command.tel, nameof(command.tel));
        NormalizeRequired(command.FullName, nameof(command.FullName));
        NormalizeRequired(command.UserType, nameof(command.UserType));
        NormalizeRequired(command.CompanyCode, nameof(command.CompanyCode));
        NormalizeRequired(command.DatabaseCode, nameof(command.DatabaseCode));
        NormalizeRequired(command.AppCode, nameof(command.AppCode));
        NormalizeRequired(command.CreatedByUserId, nameof(command.CreatedByUserId));
    }

    private static void ValidateRefreshTokenRecord(RefreshTokenRecord token)
    {
        NormalizeRequired(token.UserId, nameof(token.UserId));
        NormalizeRequired(token.TokenHash, nameof(token.TokenHash));
        NormalizeRequired(token.JwtId, nameof(token.JwtId));
        NormalizeRequired(token.DatabaseCode, nameof(token.DatabaseCode));
        NormalizeRequired(token.AppCode, nameof(token.AppCode));

        if (token.ExpiresAtUtc <= token.IssuedAtUtc)
            throw new ArgumentException("Refresh token expiry must be later than issued time.", nameof(token));

        if (token.ExpiresAtUtc <= DateTimeOffset.UtcNow)
            throw new ArgumentException("Refresh token cannot be stored after it has already expired.", nameof(token));
    }
}