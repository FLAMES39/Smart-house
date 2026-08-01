namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceLifecycleResourceOption
    {
        public int ResourceId { get; set; }
        public int UserPrimaryKey { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string ResourceType { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string ResourceStatus { get; set; } = string.Empty;

        public string DisplayText
        {
            get
            {
                if (ResourceId <= 0)
                    return ResourceName;

                var projectText = string.IsNullOrWhiteSpace(ProjectCode)
                    ? "No Project"
                    : $"Project {ProjectCode}";

                return $"{ResourceName} ({ResourceId}) - {projectText}";
            }
        }
    }
}
