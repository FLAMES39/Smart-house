using Microsoft.AspNetCore.Identity;

namespace SmartHouse.Modules.Security.Identity.Passwords;

public sealed class PasswordHashingService : IPasswordHashingService
{
    private readonly PasswordHasher<object> _passwordHasher = new();

    private static readonly object PasswordOwner = new();

    public string HashPassword(string password)
    {
        if (string.IsNullOrWhiteSpace(password))
            throw new ArgumentException("Password cannot be empty.", nameof(password));
        return _passwordHasher.HashPassword(PasswordOwner, password);
    }

    public PasswordVerificationResult VerifyPassword(string hashedPassword,string providedPassword)
    {
        if (string.IsNullOrWhiteSpace(hashedPassword))
            return PasswordVerificationResult.Failed;

        if (string.IsNullOrWhiteSpace(providedPassword))
            return PasswordVerificationResult.Failed;
        var result = _passwordHasher.VerifyHashedPassword(PasswordOwner,hashedPassword,providedPassword);
        return result switch
        {
            Microsoft.AspNetCore.Identity.PasswordVerificationResult.Success =>PasswordVerificationResult.Success,
            Microsoft.AspNetCore.Identity.PasswordVerificationResult.SuccessRehashNeeded =>PasswordVerificationResult.SuccessRehashNeeded,
            _ => PasswordVerificationResult.Failed
        };
    }
}