namespace SmartHouse.Modules.Workflow.Model
{
    public class WorkflowDefinition
    {
        public int AutoNumber { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public string WorkflowName { get; set; } = string.Empty;
        public string FlowTypeCode { get; set; } = string.Empty;
        public string DatabaseCode { get; set; } = string.Empty;
        public string Level1Role { get; set; } = string.Empty;
        public string Level2Role { get; set; } = string.Empty;
        public string Level3Role { get; set; } = string.Empty;
        public string Level4Role { get; set; } = string.Empty;
        public string Level5Role { get; set; } = string.Empty;  
        public bool IsActive { get; set; }
        public IReadOnlyList<string> RoleLevels =>
            new[] { Level1Role, Level2Role, Level3Role, Level4Role, Level5Role }
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .Select(x => x.Trim())
                .ToList();

        public string FirstRoleCode => RoleLevels.FirstOrDefault() ?? string.Empty;
    }
}
