namespace SmartHouse.Modules.Security.Identity.Claims;

public  class CurrentUserContext
{
    public bool IsAuthenticated { get; init; }

    public string DatabaseCode { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = string.Empty;
    public string UserId { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string Token { get; init; } = string.Empty;

    public bool HasDatabase => !string.IsNullOrWhiteSpace(DatabaseCode);
    public bool HasUser => !string.IsNullOrWhiteSpace(UserId);
}