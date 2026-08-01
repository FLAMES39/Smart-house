namespace SmartHouse.Modules.Execution.Outbox.Models;

public sealed record ExecutionHandlerDeliveryLease
{
    public bool Acquired { get; init; }
    public bool AlreadyCompleted { get; init; }
    public bool Busy { get; init; }

    public Guid EventId { get; init; }
    public string HandlerName { get; init; } = string.Empty;
    public Guid LockToken { get; init; }
    public int AttemptCount { get; init; }
}
