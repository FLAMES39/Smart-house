namespace SmartHouse.Modules.Execution.Models
{
    public class TaskExecutionTaskSnapshot
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string? ParentId { get; init; }
        public string? Predecessor { get; init; }
        public decimal Progress { get; init; }
        public string Status { get; init; } = string.Empty;
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
    }
}
