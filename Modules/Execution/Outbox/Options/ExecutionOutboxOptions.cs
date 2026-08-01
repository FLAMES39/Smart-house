namespace SmartHouse.Modules.Execution.Outbox.Options;

public sealed class ExecutionOutboxOptions
{
    public const string SectionName = "ExecutionOutbox";

    // Keep false until Stage 8 handlers are registered.
    public bool Enabled { get; set; }

    public int BatchSize { get; set; } = 50;
    public int MaxBatchesPerRun { get; set; } = 10;

    public int DispatcherLeaseSeconds { get; set; } = 300;
    public int EventLeaseSeconds { get; set; } = 300;
    public int HandlerLeaseSeconds { get; set; } = 600;
    public int HeartbeatSeconds { get; set; } = 30;

    public int MaxAttempts { get; set; } = 10;
    public int BaseRetrySeconds { get; set; } = 15;
    public int MaximumRetrySeconds { get; set; } = 1800;
    public double RetryJitterRatio { get; set; } = 0.20d;

    public int NoHandlerRetrySeconds { get; set; } = 300;

    public string DispatchCron { get; set; } = "* * * * *";
    public string RecoveryCron { get; set; } = "*/5 * * * *";
}
