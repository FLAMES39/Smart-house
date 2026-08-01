namespace SmartHouse.Modules.Security.Authentication.Models;

public  class AuthenticationResult
{
    public bool Succeeded { get; init; }
    public string Message { get; init; } = string.Empty;

    public string UserId { get; init; } = string.Empty;
    public string FullName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string UserType { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = string.Empty;
    public string DatabaseCode { get; init; } = string.Empty;
    public string AppCode { get; init; } = string.Empty;

    public string AccessToken { get; init; } = string.Empty;
    public string RefreshToken { get; init; } = string.Empty;
    public DateTimeOffset AccessTokenExpiresAtUtc { get; init; }
    public DateTimeOffset RefreshTokenExpiresAtUtc { get; init; }

    public static AuthenticationResult Failed(string message)
    {
        return new AuthenticationResult
        {
            Succeeded = false,
            Message = message
        };
    }
}