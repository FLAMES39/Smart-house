namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
public sealed class NotificationTargetScopeDto
{
    public int AutoNumber { get; set; }
    public string ScopeCode { get; set; } = string.Empty;
    public string ScopeName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
    public string RequiresProject { get; set; } = "0";
    public string RequiresTask { get; set; } = "0";
    public string RequiresResource { get; set; } = "0";
    public string TargetAllResources { get; set; } = "0";
}