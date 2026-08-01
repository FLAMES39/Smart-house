using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Passwords;

namespace SmartHouse.Modules.Security.Authentication.Services;

public sealed class AuthBootstrapService : IAuthBootstrapService
{
    private readonly IPasswordHashingService _passwordHasher;
    private readonly IConfiguration _configuration;
    private readonly ILogger<AuthBootstrapService> _logger;
    private readonly IDapperExecutor _db;

    public AuthBootstrapService(
        IPasswordHashingService passwordHasher,
        IConfiguration configuration,
        ILogger<AuthBootstrapService> logger,
        IDapperExecutor db)
    {
        _passwordHasher = passwordHasher ?? throw new ArgumentNullException(nameof(passwordHasher));
        _configuration = configuration ?? throw new ArgumentNullException(nameof(configuration));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task EnsureDefaultAdminAsync(CancellationToken cancellationToken = default)
    {
        var userId = GetRequiredConfig("BootstrapAdmin:UserId");
        var email = GetRequiredConfig("BootstrapAdmin:Email");
        var password = GetRequiredConfig("BootstrapAdmin:Password");
        var appCode = GetRequiredConfig("BootstrapAdmin:AppCode");
        var databaseCode = GetRequiredConfig("BootstrapAdmin:DatabaseCode");
        var companyCode = GetRequiredConfig("BootstrapAdmin:CompanyCode");

        var exists = await _db.ExecuteScalarAsync<int>(
            """
            SELECT COUNT(1)
            FROM users
            WHERE appcode = @AppCode
              AND (userid = @UserId OR LOWER(email) = LOWER(@Email));
            """,
            new
            {
                UserId = userId,
                Email = email,
                AppCode = appCode
            },
            connectionName: databaseCode,
            cancellationToken: cancellationToken);

        if (exists > 0)
            return;

        var passwordHash = _passwordHasher.HashPassword(password);
           
        await _db.ExecuteAsync(
            """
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
                1,
                0,
                0,
                0,
                'SYSTEM',
                UTC_TIMESTAMP()
            );
            """,
            new
            {
                UserId = userId,
                UserName = userId,
                Tel = _configuration["BootstrapAdmin:Tel"] ?? "0700000000",
                Email = email,
                FullName = _configuration["BootstrapAdmin:FullName"] ?? "System Administrator",
                PasswordHash = passwordHash,
                CompanyCode = companyCode,
                DatabaseCode = databaseCode,
                UserType = "Admin",
                AppCode = appCode
            },
            connectionName: databaseCode,
            cancellationToken: cancellationToken);

        _logger.LogWarning(
            "Bootstrap admin user created. UserId: {UserId}. DatabaseCode: {DatabaseCode}. AppCode: {AppCode}",
            userId,
            databaseCode,
            appCode);
    }

    private string GetRequiredConfig(string key)
    {
        var value = _configuration[key];

        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Required bootstrap configuration '{key}' is missing.");

        return value.Trim();
    }
}