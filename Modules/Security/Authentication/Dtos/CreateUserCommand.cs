namespace SmartHouse.Modules.Security.Authentication.Models;

public class CreateUserCommand
{
    public string UserId { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string tel { get; init; } = string.Empty;

    public string CompanyCode { get; init; } = string.Empty;
    public string DatabaseCode { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;

    public bool IsActive { get; init; }
    public bool RequirePasswordSetup { get; init; }
    public string CreatedByUserId { get; init; } = string.Empty;
}