namespace SmartHouse.Modules.Execution.Outbox.Models;

public sealed record ExecutionOutboxRecord
{
    public long AutoNumber { get; init; }
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }

    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;

    public int SchemaVersion { get; init; } = 1;
    public string PayloadJson { get; init; } = string.Empty;

    public string OutboxStatus { get; init; } = string.Empty;
    public DateTime OccurredAtUtc { get; init; }
    public DateTime AvailableAtUtc { get; init; }

    public int AttemptCount { get; init; }
    public string? LockedBy { get; init; }
    public Guid? LockToken { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
}
