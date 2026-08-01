namespace SmartHouse.Modules.Security.Authentication.Notifications.Options;

public sealed class SmsProviderOptions
{
    public const string SectionName = "SmsProvider";
    public string ProviderName { get; set; } = string.Empty;
    public string ApiUrl { get; set; } = string.Empty;
    public string ApiKey { get; set; } = string.Empty;
    public string SenderId { get; set; } = "SmartHouse";
    public int TimeoutSeconds { get; set; } = 30;
}