namespace SmartHouse.Modules.Security.Authentication.Notifications.Dtos;

public sealed class NotificationCategoryDto
{
    public int AutoNumber { get; set; }
    public string CategoryCode { get; set; } = string.Empty;
    public string CategoryName { get; set; } = string.Empty;
    public string Description { get; set; } = string.Empty;
    public string Status { get; set; } = string.Empty;
}