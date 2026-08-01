
namespace SmartHouse.Modules.Security.Identity.Passwords;

public interface IPasswordHashingService
{
    string HashPassword(string password);
    PasswordVerificationResult VerifyPassword(string hashedPassword,string providedPassword);
}