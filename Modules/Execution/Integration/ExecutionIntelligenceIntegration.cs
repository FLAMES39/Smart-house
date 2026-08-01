using SmartHouse.Modules.Execution.Intelligence.Interfaces;

namespace SmartHouse.Modules.Execution.Intelligence.Integration;

public sealed record ExecutionIntelligenceIntegrationEvent(Guid EventId,string DatabaseCode,string EventType,string AggregateType,string AggregateId,Guid CorrelationId,string PayloadJson,DateTime OccurredAtUtc);

public interface IExecutionIntelligenceOutboxWriter { Task WriteAsync(ExecutionIntelligenceIntegrationEvent envelope,CancellationToken cancellationToken=default); }
public interface IExecutionIntelligenceRealtimeGateway { Task BroadcastAsync(string databaseCode,string eventName,object payload,CancellationToken cancellationToken=default); }
public interface IExecutionIntelligenceNotificationGateway { Task NotifyAsync(string databaseCode,string notificationCode,string projectCode,string? taskId,object payload,CancellationToken cancellationToken=default); }

public sealed class ExecutionIntelligenceEventPublisher : IExecutionIntelligenceEventPublisher
{
    private readonly IExecutionIntelligenceOutboxWriter _outbox;
    public ExecutionIntelligenceEventPublisher(IExecutionIntelligenceOutboxWriter outbox)=>_outbox=outbox;
    public Task PublishAsync(string databaseCode,string eventType,string aggregateType,string aggregateId,object payload,Guid correlationId,CancellationToken cancellationToken=default)
        =>_outbox.WriteAsync(new(Guid.NewGuid(),databaseCode,eventType,aggregateType,aggregateId,correlationId,System.Text.Json.JsonSerializer.Serialize(payload),DateTime.UtcNow),cancellationToken);
}
