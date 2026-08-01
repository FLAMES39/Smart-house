using SmartHouse.Modules.Security.Authentication.Models;
using System.Data;

namespace SmartHouse.Modules.Security.Authentication.Interfaces;

public interface IAuthenticationRepository
{
    Task<ApplicationUser?> FindUserByUserNameOrEmailAsync(
        string userNameOrEmail,
        string appCode,
        CancellationToken cancellationToken = default);

    Task<ApplicationUser?> FindUserByIdAsync(
        string userId,
        string appCode,
        CancellationToken cancellationToken = default);

    Task<bool> UserExistsAsync(
        string userId,
        string email,
        string appCode,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task CreateUserAsync(
        CreateUserCommand command,
        string passwordHash,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task UpdateSuccessfulLoginAsync(
        string userId,
        string appCode,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task IncrementFailedLoginAsync(
        string userId,
        string appCode,
        int failedAttempts,
        DateTime? lockoutEndUtc,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task StoreRefreshTokenAsync(
        RefreshTokenRecord token,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task<RefreshTokenRecord?> FindRefreshTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task RevokeRefreshTokenAsync(
        long tokenId,
        string? replacedByTokenHash,
        string? revokedByIp,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task StorePasswordResetTokenAsync(
    PasswordResetTokenRecord token,
    IDbTransaction? transaction = null,
    CancellationToken cancellationToken = default);

    Task<PasswordResetTokenRecord?> FindPasswordResetTokenAsync(
        string tokenHash,
        CancellationToken cancellationToken = default);

    Task MarkPasswordResetTokenUsedAsync(
        long tokenId,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);

    Task UpdatePasswordHashAsync(
        string userId,
        string appCode,
        string passwordHash,
        IDbTransaction? transaction = null,
        CancellationToken cancellationToken = default);
    Task IncrementPasswordResetAttemptAsync(long tokenId,IDbTransaction? transaction = null,CancellationToken cancellationToken = default);
}