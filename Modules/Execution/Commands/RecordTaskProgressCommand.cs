namespace SmartHouse.Modules.Execution.Commands
{
    public class RecordTaskProgressCommand
    {
        public Guid CommandId { get; init; } = Guid.NewGuid();
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public decimal NewProgress { get; init; }
        public decimal Work { get; init; }
        public string Notes { get; init; } = string.Empty;
        public string Comment { get; init; } = string.Empty;
        public string Source { get; init; } = "TaskProgressWorkspace";
    }
}
