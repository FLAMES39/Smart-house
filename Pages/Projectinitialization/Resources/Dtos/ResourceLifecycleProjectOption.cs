namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceLifecycleProjectOption
    {
        public string ProjectCode { get; set; } = string.Empty;

        public string DisplayText
        {
            get
            {
                return string.IsNullOrWhiteSpace(ProjectCode)
                    ? "-"
                    : $"Project {ProjectCode}";
            }
        }
    }
}
