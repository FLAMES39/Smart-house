using Microsoft.Extensions.Options;
using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authentication.Models;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Options;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Passwords;
using System.Security.Cryptography;
using System.Text;

namespace SmartHouse.Modules.Security.Authentication.Services;

public sealed class PasswordResetService : IPasswordResetService
{
    private const int MinimumOtpLength = 6;
    private const int MaximumOtpLength = 10;

    private readonly PasswordResetOptions _options;
    private readonly IAuthenticationRepository _repository;
    private readonly IPasswordHashingService _passwordHashingService;
    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly IAuthNotificationService _authNotificationService;
    private readonly ILogger<PasswordResetService> _logger;

    public PasswordResetService(
        IOptions<PasswordResetOptions> options,
        IAuthenticationRepository repository,
        IPasswordHashingService passwordHashingService,
        IDatabaseTransactionRunner transactionRunner,
        IAuthNotificationService authNotificationService,
        ILogger<PasswordResetService> logger)
    {
        _options = options.Value ?? throw new ArgumentNullException(nameof(options));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _passwordHashingService = passwordHashingService ?? throw new ArgumentNullException(nameof(passwordHashingService));
        _transactionRunner = transactionRunner ?? throw new ArgumentNullException(nameof(transactionRunner));
        _authNotificationService = authNotificationService ?? throw new ArgumentNullException(nameof(authNotificationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ValidateOptions(_options);
    }

    public async Task RequestPasswordResetAsync(ForgotPasswordRequest request,string? ipAddress = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var email = NormalizeRequired(request.Email, nameof(request.Email));
        var appCode = NormalizeRequired(request.AppCode, nameof(request.AppCode));

        var user = await _repository.FindUserByUserNameOrEmailAsync(
            email,
            appCode,
            cancellationToken);

        if (user is null || !user.IsActive)
        {
            _logger.LogInformation(
                "Password reset requested. No active account exposed. Email: {Email}, AppCode: {AppCode}",
                email,
                appCode);

            return;
        }

        var issuedAt = DateTimeOffset.UtcNow;
        var expiresAt = issuedAt.AddMinutes(_options.ExpiryMinutes);
        var otp = GenerateNumericOtp(_options.OtpLength);
        var otpHash = HashOtp(otp);

        var tokenRecord = new PasswordResetTokenRecord
        {
            UserId = user.UserId,
            Email = user.Email,
            TokenHash = otpHash,
            DatabaseCode = user.DatabaseCode,
            AppCode = user.AppCode,
            IssuedAtUtc = issuedAt,
            ExpiresAtUtc = expiresAt,
            UsedAtUtc = null,
            CreatedByIp = ipAddress,
            AttemptCount = 0,
            MaxAttempts = _options.MaxAttempts
        };

        await _repository.StorePasswordResetTokenAsync(
            tokenRecord,
            cancellationToken: cancellationToken);

        await _authNotificationService.SendPasswordResetOtpAsync(
            user,
            otp,
            _options.ExpiryMinutes,
            cancellationToken);

        _logger.LogInformation(
            "Password reset OTP generated and dispatched. UserId: {UserId}. ExpiresAtUtc: {ExpiresAtUtc}",
            user.UserId,
            expiresAt);
    }

    public async Task ResetPasswordAsync(ResetPasswordRequest request,string? ipAddress = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var userId = NormalizeRequired(request.UserId, nameof(request.UserId));
        var otp = NormalizeRequired(request.Otp, nameof(request.Otp));
        var databaseCode = NormalizeRequired(request.DatabaseCode, nameof(request.DatabaseCode));
        var newPassword = NormalizeRequired(request.NewPassword, nameof(request.NewPassword));

        var otpHash = HashOtp(otp);

        var tokenRecord = await _repository.FindPasswordResetTokenAsync(
            otpHash,
            cancellationToken);

        if (tokenRecord is null)
            throw new UnauthorizedAccessException("Invalid or expired password reset OTP.");

        if (!string.Equals(tokenRecord.UserId, userId, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Invalid password reset OTP.");

        if (!string.Equals(tokenRecord.DatabaseCode, databaseCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("Invalid password reset OTP.");

        if (!tokenRecord.IsActive)
            throw new UnauthorizedAccessException("Password reset OTP is no longer active.");
        if (!tokenRecord.HasAttemptsRemaining)
            throw new UnauthorizedAccessException("Maximum OTP attempts exceeded.");
        var user = await _repository.FindUserByIdAsync(
            tokenRecord.UserId,
            tokenRecord.AppCode,
            cancellationToken);

        if (user is null)
            throw new InvalidOperationException("The user account no longer exists.");

        if (!user.IsActive)
            throw new InvalidOperationException("The user account is inactive.");

        var newPasswordHash = _passwordHashingService.HashPassword(newPassword);

        await _transactionRunner.ExecuteAsync(
            async (_, transaction, token) =>
            {
                await _repository.UpdatePasswordHashAsync(
                    user.UserId,
                    user.AppCode,
                    newPasswordHash,
                    transaction,
                    token);

                await _repository.MarkPasswordResetTokenUsedAsync(
                    tokenRecord.Id,
                    transaction,
                    token);
            },
            cancellationToken: cancellationToken);

        _logger.LogInformation(
            "Password reset completed using OTP. UserId: {UserId}. IpAddress: {IpAddress}",
            user.UserId,
            ipAddress);
    }

    private static string GenerateNumericOtp(int length)
    {
        Span<char> digits = stackalloc char[length];

        for (var i = 0; i < length; i++)
        {
            digits[i] = (char)('0' + RandomNumberGenerator.GetInt32(0, 10));
        }

        return new string(digits);
    }

    private static string HashOtp(string otp)
    {
        var normalizedOtp = NormalizeRequired(otp, nameof(otp));
        var otpBytes = Encoding.UTF8.GetBytes(normalizedOtp);
        var hashBytes = SHA256.HashData(otpBytes);
        return Convert.ToBase64String(hashBytes);
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} cannot be empty.", parameterName);

        return value.Trim();
    }

    private static void ValidateOptions(PasswordResetOptions options)
    {
        if (options.OtpLength < MinimumOtpLength || options.OtpLength > MaximumOtpLength)
            throw new InvalidOperationException($"OTP length must be between {MinimumOtpLength} and {MaximumOtpLength}.");

        if (options.ExpiryMinutes <= 0)
            throw new InvalidOperationException("Password reset OTP expiry minutes must be greater than zero.");

        if (options.MaxAttempts <= 0)
            throw new InvalidOperationException("Password reset maximum attempts must be greater than zero.");
    }
}