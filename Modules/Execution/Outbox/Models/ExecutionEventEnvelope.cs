using System.Text.Json;

namespace SmartHouse.Modules.Execution.Outbox.Models;

public sealed record ExecutionEventEnvelope
{
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }

    public string DatabaseCode { get; init; } = string.Empty;
    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public int SchemaVersion { get; init; }
    public int DeliveryAttempt { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public JsonElement Payload { get; init; }
}

public sealed record ExecutionEventContext
{
    public string DatabaseCode { get; init; } = string.Empty;
    public string WorkerId { get; init; } = string.Empty;
    public Guid EventLockToken { get; init; }
    public int DeliveryAttempt { get; init; }
}
