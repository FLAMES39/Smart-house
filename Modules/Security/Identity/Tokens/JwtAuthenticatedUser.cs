namespace SmartHouse.Modules.Security.Identity.Tokens;

public class JwtAuthenticatedUser
{
    public string UserId { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = string.Empty;
    public string DatabaseCode { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;
    public string TokenReference { get; init; } = string.Empty;
}