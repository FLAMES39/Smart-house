namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceParentOption
    {
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string DisplayText =>
            string.IsNullOrWhiteSpace(Email)
                ? $"{ResourceId} - {ResourceName}"
                : $"{ResourceId} - {ResourceName} ({Email})";
    }
}
