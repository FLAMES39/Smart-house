using SmartHouse.Modules.Security.Authentication.Dtos;

namespace SmartHouse.Modules.Security.Authentication.Interfaces;

public interface IPasswordResetService
{
    Task RequestPasswordResetAsync(ForgotPasswordRequest request,string? ipAddress = null,CancellationToken cancellationToken = default);
    Task ResetPasswordAsync(ResetPasswordRequest request,string? ipAddress = null,CancellationToken cancellationToken = default);
}