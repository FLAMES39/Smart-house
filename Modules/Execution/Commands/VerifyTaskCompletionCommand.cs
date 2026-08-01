namespace SmartHouse.Modules.Execution.Commands
{
    public record VerifyTaskCompletionCommand
    {
        public Guid CommandId { get; init; } = Guid.NewGuid();
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public string VerificationComment { get; init; } = string.Empty;
        public string Source { get; init; } = "TaskCompletionVerification";
    }
}
