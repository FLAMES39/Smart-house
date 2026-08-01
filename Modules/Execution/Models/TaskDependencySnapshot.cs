namespace SmartHouse.Modules.Execution.Models
{
    public class TaskDependencySnapshot
    {
        public int TaskId { get; init; }
        public string Name { get; init; } = string.Empty;
        public decimal Progress { get; init; }
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
    }
}
