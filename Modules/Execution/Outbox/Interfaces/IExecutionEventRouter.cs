using SmartHouse.Modules.Execution.Outbox.Models;

namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionEventRouter
{
    Task RouteAsync(
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken = default);
}
