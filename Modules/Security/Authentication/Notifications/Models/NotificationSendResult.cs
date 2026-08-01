namespace SmartHouse.Modules.Security.Authentication.Notifications.Models;

public sealed class NotificationSendResult
{
    public bool Succeeded { get; init; }
    public string Message { get; init; } = string.Empty;

    public static NotificationSendResult Success(string message = "Notification sent successfully.")
    {
        return new NotificationSendResult
        {
            Succeeded = true,
            Message = message
        };
    }

    public static NotificationSendResult Failed(string message)
    {
        return new NotificationSendResult
        {
            Succeeded = false,
            Message = message
        };
    }
}