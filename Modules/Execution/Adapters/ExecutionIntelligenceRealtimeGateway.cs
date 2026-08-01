using SmartHouse.Modules.Execution.Intelligence.Integration;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class ExecutionIntelligenceRealtimeGateway : IExecutionIntelligenceRealtimeGateway
{
    private readonly IExecutionRealtimePublisher _publisher;
    public ExecutionIntelligenceRealtimeGateway(IExecutionRealtimePublisher publisher) =>
        _publisher = publisher ?? throw new ArgumentNullException(nameof(publisher));

    public Task BroadcastAsync(string databaseCode, string eventName, object payload, CancellationToken cancellationToken = default)
    {
        // Prefer the transactional outbox event path. This adapter exists for explicit operational broadcasts.
        var data = new ExecutionEventData
        {
            EventId = Guid.NewGuid(), CorrelationId = Guid.NewGuid(), DatabaseCode = databaseCode,
            EventType = eventName, OccurredAtUtc = DateTime.UtcNow
        };
        return _publisher.PublishAsync(data, cancellationToken);
    }
}
