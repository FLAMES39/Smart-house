namespace SmartHouse.Modules.Execution.Models
{
    public class ExecutionCommandJournalRecord
    {
        public Guid CommandId { get; init; }
        public string CommandStatus { get; init; } = string.Empty;
        public string? ResultJson { get; init; }
    }
}
