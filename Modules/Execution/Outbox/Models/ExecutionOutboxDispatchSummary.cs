namespace SmartHouse.Modules.Execution.Outbox.Models;

public sealed record ExecutionOutboxDispatchSummary
{
    public string DatabaseCode { get; init; } = string.Empty;
    public string WorkerId { get; init; } = string.Empty;

    public bool DispatcherLeaseAcquired { get; init; }
    public int BatchesClaimed { get; init; }
    public int EventsClaimed { get; init; }
    public int EventsPublished { get; init; }
    public int EventsRetried { get; init; }
    public int EventsDeadLettered { get; init; }
    public int EventsDeferred { get; init; }

    public DateTime StartedAtUtc { get; init; }
    public DateTime CompletedAtUtc { get; init; }

    public TimeSpan Duration =>
        CompletedAtUtc >= StartedAtUtc
            ? CompletedAtUtc - StartedAtUtc
            : TimeSpan.Zero;
}
