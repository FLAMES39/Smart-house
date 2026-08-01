namespace SmartHouse.Pages.Projectinitialization.Projects.Models
{
    public class CurrentProjectContext
    {
        public const string AllProjectsCode = "__ALL__";
        public string ProjectId { get; init; } = string.Empty;
        public string ProjectName { get; init; } = string.Empty;
        public bool IsAllProjects { get; init; }
        public bool HasProject =>IsAllProjects || !string.IsNullOrWhiteSpace(ProjectId);
    }
}
  