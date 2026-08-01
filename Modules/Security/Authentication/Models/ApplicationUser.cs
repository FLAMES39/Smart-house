namespace SmartHouse.Modules.Security.Authentication.Models;

public  class ApplicationUser
{
    public string UserId { get; init; } = string.Empty;
    public string UserName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string PasswordHash { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = string.Empty;
    public string DatabaseCode { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;
    public string tel { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public bool IsLocked { get; init; }
    public int FailedLoginAttempts { get; init; }
    public DateTime? LockoutEndUtc { get; init; }
    public DateTime? LastLoginUtc { get; init; }
    public DateTime CreatedAtUtc { get; init; }
}