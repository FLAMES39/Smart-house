namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;

public sealed record ExecutionOutboxOperationsActor
{
    public string UserId { get; init; } = string.Empty;
    public string? DisplayName { get; init; }
    public string? IpAddress { get; init; }
    public string? UserAgent { get; init; }
}

public sealed record ExecutionOutboxOperationResult
{
    public Guid OperationId { get; init; }
    public Guid EventId { get; init; }
    public string ResultCode { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public string? PreviousStatus { get; init; }
    public string? CurrentStatus { get; init; }
    public bool Succeeded { get; init; }
    public bool WasIdempotentReplay { get; init; }
}

public sealed record ExecutionOutboxOperationsFilter
{
    public string? Status { get; init; }
    public string? EventType { get; init; }
    public string? AggregateType { get; init; }
    public string? AggregateId { get; init; }
    public Guid? CorrelationId { get; init; }
    public string? ErrorCode { get; init; }
    public DateTime? OccurredFromUtc { get; init; }
    public DateTime? OccurredToUtc { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 50;
}

public sealed record ExecutionOutboxOperationsPage
{
    public IReadOnlyList<ExecutionOutboxOperationsListItem> Items { get; init; } = [];
    public int PageNumber { get; init; }
    public int PageSize { get; init; }
    public long TotalCount { get; init; }
}

public sealed record ExecutionOutboxOperationsListItem
{
    public long AutoNumber { get; init; }
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public string OutboxStatus { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public DateTime AvailableAtUtc { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }
}

public sealed record ExecutionOutboxEventDetails
{
    public long AutoNumber { get; init; }
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public int SchemaVersion { get; init; }
    public string PayloadJson { get; init; } = string.Empty;
    public string OutboxStatus { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public DateTime AvailableAtUtc { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }
    public DateTime? PublishedAtUtc { get; init; }
    public DateTime? DeadLetteredAtUtc { get; init; }
    public string? LockedBy { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }
    public IReadOnlyList<ExecutionHandlerDeliveryDetails> HandlerDeliveries { get; init; } = [];
    public IReadOnlyList<ExecutionOutboxOperationAuditItem> Operations { get; init; } = [];
}

public sealed record ExecutionHandlerDeliveryDetails
{
    public string HandlerName { get; init; } = string.Empty;
    public string DeliveryStatus { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime? StartedAtUtc { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public string? LockedBy { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }
}

public sealed record ExecutionOutboxOperationAuditItem
{
    public Guid OperationId { get; init; }
    public string OperationType { get; init; } = string.Empty;
    public string OperationStatus { get; init; } = string.Empty;
    public string ActorUserId { get; init; } = string.Empty;
    public string? ReasonCode { get; init; }
    public string? Comment { get; init; }
    public string? PreviousStatus { get; init; }
    public string? ResultingStatus { get; init; }
    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
}

public sealed record ExecutionOutboxOperationsOverview
{
    public long Pending { get; init; }
    public long Processing { get; init; }
    public long Retry { get; init; }
    public long Published { get; init; }
    public long DeadLetter { get; init; }
    public long Ignored { get; init; }
    public DateTime? OldestActionableEventUtc { get; init; }
    public DateTime? OldestDeadLetterUtc { get; init; }
    public long ExpiredEventLeases { get; init; }
    public long ExpiredHandlerLeases { get; init; }
}
