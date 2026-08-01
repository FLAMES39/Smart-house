namespace SmartHouse.Modules.Security.Authentication.Notifications.Models;

public sealed class SmsMessage
{
    public string PhoneNumber { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}