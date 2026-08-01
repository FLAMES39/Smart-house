using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;

public abstract record ExecutionOutboxOperationCommand
{
    public Guid OperationId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public Guid EventId { get; init; }
    public string ReasonCode { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public ExecutionOutboxOperationsActor Actor { get; init; } = new();
}

public sealed record RequeueDeadLetterEventCommand
    : ExecutionOutboxOperationCommand
{
    public bool ResetNonCompletedHandlers { get; init; } = true;
}

public sealed record ReplayExecutionHandlerCommand
    : ExecutionOutboxOperationCommand
{
    public string HandlerName { get; init; } = string.Empty;
}

public sealed record IgnoreExecutionOutboxEventCommand
    : ExecutionOutboxOperationCommand;

public sealed record ReleaseExecutionOutboxLeaseCommand
    : ExecutionOutboxOperationCommand;
