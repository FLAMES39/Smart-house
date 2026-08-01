using SmartHouse.Modules.Security.Authentication.Notifications.Models;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface;

public interface ISmsSender
{
    Task<NotificationSendResult> SendAsync(SmsMessage message,CancellationToken cancellationToken = default);
}