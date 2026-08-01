using SmartHouse.Modules.Security.Authentication.Notifications.Models;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface;

public interface IEmailSender
{
    Task<NotificationSendResult> SendAsync(EmailMessage message,CancellationToken cancellationToken = default);
}