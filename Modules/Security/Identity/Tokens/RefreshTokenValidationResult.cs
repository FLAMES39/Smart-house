namespace SmartHouse.Modules.Security.Identity.Tokens;

public class RefreshTokenValidationResult
{
    public bool IsValid { get; init; }
    public string? FailureReason { get; init; }

    public static RefreshTokenValidationResult Success()
    {
        return new RefreshTokenValidationResult { IsValid = true };
    }

    public static RefreshTokenValidationResult Failed(string reason)
    {
        return new RefreshTokenValidationResult
        {
            IsValid = false,
            FailureReason = reason
        };
    }
}