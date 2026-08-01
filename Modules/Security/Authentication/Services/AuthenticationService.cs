using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authentication.Models;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Security.Identity.Passwords;
using SmartHouse.Modules.Security.Identity.Tokens;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;
using System.Security.Cryptography;

namespace SmartHouse.Modules.Security.Authentication.Services;

public sealed class AuthenticationService : IAuthenticationService
{
    private const int MaxFailedLoginAttempts = 5;
    private static readonly TimeSpan LockoutDuration = TimeSpan.FromMinutes(15);

    private readonly IAuthenticationRepository _repository;
    private readonly IPasswordHashingService _passwordHashingService;
    private readonly IJwtTokenService _jwtTokenService;
    private readonly IRefreshTokenService _refreshTokenService;
    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<AuthenticationService> _logger;
    private readonly IResourceIdentityLinkService _resourceIdentityLinkService;
    private readonly IUserInvitationService _userInvitationService;
    public AuthenticationService(
        IAuthenticationRepository repository,
        IPasswordHashingService passwordHashingService,
        IJwtTokenService jwtTokenService, IUserInvitationService userInvitationService,
        IRefreshTokenService refreshTokenService,
        IDatabaseTransactionRunner transactionRunner,
        ICurrentUserService currentUserService, IResourceIdentityLinkService resourceIdentityLinkService,
        ILogger<AuthenticationService> logger)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _passwordHashingService = passwordHashingService ?? throw new ArgumentNullException(nameof(passwordHashingService));
        _jwtTokenService = jwtTokenService ?? throw new ArgumentNullException(nameof(jwtTokenService));
        _refreshTokenService = refreshTokenService ?? throw new ArgumentNullException(nameof(refreshTokenService));
        _transactionRunner = transactionRunner ?? throw new ArgumentNullException(nameof(transactionRunner));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _userInvitationService = userInvitationService ?? throw new ArgumentNullException(nameof(userInvitationService));
        _resourceIdentityLinkService = resourceIdentityLinkService ?? throw new ArgumentNullException(nameof(resourceIdentityLinkService));
    }   

    public async Task<AuthenticationResult> LoginAsync(LoginRequest request,string? ipAddress = null,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var user = await _repository.FindUserByUserNameOrEmailAsync(request.UserNameOrEmail,request.AppCode,cancellationToken);
        if (user is null)
        {
            _logger.LogWarning(  
                "Login failed. User not found. UsernameOrEmail: {UserNameOrEmail}",
                request.UserNameOrEmail);

            return AuthenticationResult.Failed("Invalid username or password.");
        }

        if (!user.IsActive)
        {
            return AuthenticationResult.Failed("The user account is inactive.");
        }

        if (user.IsLocked &&
            user.LockoutEndUtc.HasValue &&
            user.LockoutEndUtc.Value > DateTime.UtcNow)
        {
            return AuthenticationResult.Failed("The account is currently locked.");
        }

        var passwordVerificationResult = _passwordHashingService.VerifyPassword(user.PasswordHash,request.Password);
        if (passwordVerificationResult == PasswordVerificationResult.Failed)
        {
            var failedAttempts = user.FailedLoginAttempts + 1;
            DateTime? lockoutEndUtc = null;
            if (failedAttempts >= MaxFailedLoginAttempts)
            {
                lockoutEndUtc = DateTime.UtcNow.Add(LockoutDuration);
            }
            await _repository.IncrementFailedLoginAsync(user.UserId,user.AppCode,failedAttempts,lockoutEndUtc,cancellationToken: cancellationToken);
            return AuthenticationResult.Failed("Invalid username or password.");
        }

        await _repository.UpdateSuccessfulLoginAsync(user.UserId,user.AppCode,cancellationToken: cancellationToken);

        var jwtUser = new JwtAuthenticatedUser
        {
            UserId = user.UserId,
            Email = user.Email,
            UserType = user.UserType,
            CompanyCode = user.CompanyCode,
            DatabaseCode = user.DatabaseCode,
            AppCode = user.AppCode
        };

        var accessToken = _jwtTokenService.GenerateAccessToken(jwtUser);

        var refreshToken = _refreshTokenService.GenerateRefreshToken();

        var refreshTokenRecord = new RefreshTokenRecord
        {
            UserId = user.UserId,
            TokenHash = refreshToken.TokenHash,
            JwtId = Guid.NewGuid().ToString("N"),
            DatabaseCode = user.DatabaseCode,
            AppCode = user.AppCode,
            IssuedAtUtc = refreshToken.IssuedAtUtc,
            ExpiresAtUtc = refreshToken.ExpiresAtUtc,
            CreatedByIp = ipAddress
        };

        await _repository.StoreRefreshTokenAsync(refreshTokenRecord,cancellationToken: cancellationToken);
        _logger.LogInformation(
            "User logged in successfully. UserId: {UserId}",
            user.UserId);

        return new AuthenticationResult
        {
            Succeeded = true,
            Message = "Authentication successful.",

            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            UserType = user.UserType,
            CompanyCode = user.CompanyCode,
            DatabaseCode = user.DatabaseCode,
            AppCode = user.AppCode,

            AccessToken = accessToken.AccessToken,
            RefreshToken = refreshToken.PlainToken,

            AccessTokenExpiresAtUtc = accessToken.ExpiresAtUtc,
            RefreshTokenExpiresAtUtc = refreshToken.ExpiresAtUtc
        };
    }

    public async Task<AuthenticationResult> RefreshTokenAsync(string refreshToken,string? ipAddress = null,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(refreshToken))
            return AuthenticationResult.Failed("Refresh token is required.");

        var tokenHash = _refreshTokenService.HashRefreshToken(refreshToken);

        var existingToken = await _repository.FindRefreshTokenAsync(
            tokenHash,
            cancellationToken);

        if (existingToken is null)
            return AuthenticationResult.Failed("Refresh token is invalid.");

        if (!existingToken.IsActive)
            return AuthenticationResult.Failed("Refresh token is no longer active.");

        var user = await _repository.FindUserByIdAsync(
            existingToken.UserId,
            existingToken.AppCode,
            cancellationToken);

        if (user is null)
            return AuthenticationResult.Failed("The associated user no longer exists.");

        if (!user.IsActive)
            return AuthenticationResult.Failed("The user account is inactive.");

        var newAccessToken = _jwtTokenService.GenerateAccessToken(
            new JwtAuthenticatedUser
            {
                UserId = user.UserId,
                Email = user.Email,
                UserType = user.UserType,
                CompanyCode = user.CompanyCode,
                DatabaseCode = user.DatabaseCode,
                AppCode = user.AppCode
            });

        var newRefreshToken = _refreshTokenService.GenerateRefreshToken();

        await _transactionRunner.ExecuteAsync(
            async (_, transaction, token) =>
            {
                await _repository.RevokeRefreshTokenAsync(
                    existingToken.Id,
                    newRefreshToken.TokenHash,
                    ipAddress,
                    transaction,
                    token);

                await _repository.StoreRefreshTokenAsync(
                    new RefreshTokenRecord
                    {
                        UserId = user.UserId,
                        TokenHash = newRefreshToken.TokenHash,
                        JwtId = Guid.NewGuid().ToString("N"),
                        DatabaseCode = user.DatabaseCode,
                        AppCode = user.AppCode,
                        IssuedAtUtc = newRefreshToken.IssuedAtUtc,
                        ExpiresAtUtc = newRefreshToken.ExpiresAtUtc,
                        CreatedByIp = ipAddress
                    },
                    transaction,
                    token);
            },
            cancellationToken: cancellationToken);

        return new AuthenticationResult
        {
            Succeeded = true,
            Message = "Token refreshed successfully.",

            UserId = user.UserId,
            FullName = user.FullName,
            Email = user.Email,
            UserType = user.UserType,
            CompanyCode = user.CompanyCode,
            DatabaseCode = user.DatabaseCode,
            AppCode = user.AppCode,

            AccessToken = newAccessToken.AccessToken,
            RefreshToken = newRefreshToken.PlainToken,

            AccessTokenExpiresAtUtc = newAccessToken.ExpiresAtUtc,
            RefreshTokenExpiresAtUtc = newRefreshToken.ExpiresAtUtc
        };
    }

    public async Task CreateUserAsync(AdminCreateUserRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        var userExists = await _repository.UserExistsAsync(
            request.UserId,
            request.Email,
            currentUser.AppCode,
            cancellationToken: cancellationToken);

        if (userExists)
            throw new InvalidOperationException("A user with the same ID or email already exists.");

        //var temporaryPassword = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));
        var temporaryPassword =$"SH@{RandomNumberGenerator.GetInt32(100000, 999999)}";
        var passwordHash = _passwordHashingService.HashPassword(temporaryPassword);

        var command = new CreateUserCommand
        {
            UserId = request.UserId,
            Email = request.Email,
            FullName = request.FullName,
            tel = request.tel,
            UserType = request.UserType,

            CompanyCode = currentUser.CompanyCode,
            DatabaseCode = currentUser.DatabaseCode,
            AppCode = currentUser.AppCode,

            CreatedByUserId = currentUser.UserId,

            IsActive = request.IsActive,
            RequirePasswordSetup = request.RequirePasswordSetup
        };
        await _repository.CreateUserAsync(command,passwordHash,cancellationToken: cancellationToken);
        _logger.LogInformation(
            "User created successfully. UserId: {UserId}. CreatedBy: {CreatedBy}",
            request.UserId,
            currentUser.UserId);
            if (!int.TryParse(command.UserId, out var resourceId))
            {
                throw new InvalidOperationException(
                    "UserId must be numeric because it links to resources.resourceid.");
            }

            await _resourceIdentityLinkService.EnsureResourceExistsForUserAsync(
                new ResourceIdentityLink
                {
                    ResourceId = resourceId,
                    ResourceName = command.FullName,
                    ParentResourceId = request.ParentResourceId,
                    Email = command.Email,
                    Tel = command.tel,
                    ResourceType = "Human",
                    ResourceStatus = command.IsActive ? "Active" : "Inactive",
                    ResourceAvailability = "Available"

                });
        await _userInvitationService.SendUserInvitationAsync(
            userId: request.UserId,
            fullName: request.FullName,
            email: request.Email,
            tel: request.tel,
            temporaryPassword: temporaryPassword,
            cancellationToken: cancellationToken);
    }
}