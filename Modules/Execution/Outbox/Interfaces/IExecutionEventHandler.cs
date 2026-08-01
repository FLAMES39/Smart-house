using SmartHouse.Modules.Execution.Outbox.Models;

namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionEventHandler
{
    string HandlerName { get; }
    int Order { get; }

    bool CanHandle(string eventType);

    Task HandleAsync(
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken = default);
}
