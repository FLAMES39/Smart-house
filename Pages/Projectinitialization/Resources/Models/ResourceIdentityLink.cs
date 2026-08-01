namespace SmartHouse.Pages.Projectinitialization.Resources.Models;

public sealed class ResourceIdentityLink
{
    public int ResourceId { get; set; }
    public string UserId { get; set; } = string.Empty;
    public string ResourceName { get; set; } = string.Empty;
    public string Email { get; set; } = string.Empty;
    public string Tel { get; set; } = string.Empty;
    public string ResourceType { get; set; } = "Human";
    public string ResourceStatus { get; set; } = "Active";
    public string ResourceAvailability { get; set; } = "Available";
    public int? ParentResourceId { get; set; }
}
