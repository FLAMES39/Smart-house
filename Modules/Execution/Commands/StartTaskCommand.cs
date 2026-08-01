namespace SmartHouse.Modules.Execution.Commands
{
    public record StartTaskCommand
    {
        public Guid CommandId { get; init; } = Guid.NewGuid();
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public string Comment { get; init; } = string.Empty;
        public string Source { get; init; } = "TaskStatus";
    }
}
