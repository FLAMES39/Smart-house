namespace SmartHouse.Modules.Security.Identity.Passwords;

public enum PasswordVerificationResult
{
    Failed = 0,
    Success = 1,
    SuccessRehashNeeded = 2
}