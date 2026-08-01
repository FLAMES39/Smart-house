using SmartHouse.Modules.Security.Authentication.Models;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface;

public interface IAuthNotificationService
{
    Task SendPasswordResetOtpAsync(ApplicationUser user,string otp,int expiryMinutes,CancellationToken cancellationToken = default);
}