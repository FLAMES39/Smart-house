using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Application.Models;

public enum WorkspaceLoadState
{
    Initial,
    Loading,
    Ready,
    Empty,
    Unauthorized,
    Error
}

public sealed record WorkspaceError(
    string Title,
    string Message,
    string? Code = null);

public sealed record Stage12TaskRow
{
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public int? ParentTaskId { get; init; }
    public string Name { get; init; } = string.Empty;
    public string LegacyStatus { get; init; } = string.Empty;
    public decimal Progress { get; init; }
    public decimal Work { get; init; }
    public decimal Duration { get; init; }
    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }
    public TaskExecutionState State { get; init; }
    public TaskExecutionPhase Phase { get; init; }
    public string? VerificationStatus { get; init; }
    public long Version { get; init; }
    public bool IsParent { get; init; }
    public string? ReasonCode { get; init; }
    public string? Reason { get; init; }
    public DateTime? ExpectedResolutionAtUtc { get; init; }
}

public sealed record CommandFeedback
{
    public bool Succeeded { get; init; }
    public bool IsConcurrencyConflict { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public IReadOnlyList<ExecutionValidationIssue> Issues { get; init; } =
        Array.Empty<ExecutionValidationIssue>();

    public static CommandFeedback Success(
        string code,
        string message) =>
        new()
        {
            Succeeded = true,
            Code = code,
            Message = message
        };

    public static CommandFeedback Failure(
        string code,
        string message,
        bool isConcurrencyConflict = false,
        IReadOnlyList<ExecutionValidationIssue>? issues = null) =>
        new()
        {
            Succeeded = false,
            IsConcurrencyConflict = isConcurrencyConflict,
            Code = code,
            Message = message,
            Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
        };
}

public sealed record IntelligenceDashboardRow
{
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskName { get; init; } = string.Empty;
    public decimal RiskScore { get; init; }
    public string RiskBand { get; init; } = string.Empty;
    public decimal Confidence { get; init; }
    public decimal ForecastCompletionProbability { get; init; }
    public DateTime? ForecastCompletionAtUtc { get; init; }
    public int ForecastDelayDays { get; init; }
    public DateTime CalculatedAtUtc { get; init; }
    public string ModelVersion { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;
}

public sealed record ModelGovernanceRow
{
    public Guid ModelId { get; init; }
    public string ModelCode { get; init; } = string.Empty;
    public string Name { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public bool IsActive { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? ApprovedAtUtc { get; init; }
    public DateTime EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtc { get; init; }
    public decimal? Precision { get; init; }
    public decimal? Recall { get; init; }
    public decimal? DriftScore { get; init; }
    public string MetricStatus { get; init; } = "Unknown";
    public int? MetricSampleSize { get; init; }
    public long RowVersion { get; init; }

    public bool IsSubmittable =>
        string.Equals(
            Status,
            "Draft",
            StringComparison.OrdinalIgnoreCase);

    public bool IsDecisionable =>
        string.Equals(
            Status,
            "PendingApproval",
            StringComparison.OrdinalIgnoreCase);
}

public sealed record OperationHealthSnapshot
{
    public Guid SnapshotId { get; init; }
    public string OverallStatus { get; init; } = "Unknown";
    public long PendingCommands { get; init; }
    public long StaleCommands { get; init; }
    public long PendingOutbox { get; init; }
    public long RetryOutbox { get; init; }
    public long DeadLetterOutbox { get; init; }
    public long ExpiredEventLeases { get; init; }
    public long ExpiredHandlerLeases { get; init; }
    public long ActiveSlaInstances { get; init; }
    public long ActiveSlaBreaches { get; init; }
    public long WorkflowIntegrityFindings { get; init; }
    public long FailedNotificationDeliveries { get; init; }
    public DateTime? OldestPendingOutboxUtc { get; init; }
    public DateTime CapturedAtUtc { get; init; }
}

public sealed record OperationEventSearch
{
    public string? Status { get; init; }
    public string? EventType { get; init; }
    public string? AggregateType { get; init; }
    public string? AggregateId { get; init; }
    public Guid? CorrelationId { get; init; }
    public DateTime? OccurredFromUtc { get; init; }
    public DateTime? OccurredToUtc { get; init; }
    public int PageNumber { get; init; } = 1;
    public int PageSize { get; init; } = 100;
}

public sealed record OperationEventPage
{
    public IReadOnlyList<OperationEventRow> Items { get; init; } =
        Array.Empty<OperationEventRow>();
    public int PageNumber { get; init; }
    public int PageSize { get; init; }
    public long TotalCount { get; init; }
}

public sealed record OperationEventRow
{
    public long AutoNumber { get; init; }
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime OccurredAtUtc { get; init; }
    public DateTime AvailableAtUtc { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }
}

public sealed record OperationEventDetails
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
    public string Status { get; init; } = string.Empty;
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
    public IReadOnlyList<OperationHandlerRow> Handlers { get; init; } =
        Array.Empty<OperationHandlerRow>();
    public IReadOnlyList<OperationAuditRow> Operations { get; init; } =
        Array.Empty<OperationAuditRow>();
}

public sealed record OperationHandlerRow
{
    public string HandlerName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int AttemptCount { get; init; }
    public DateTime? StartedAtUtc { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public string? LockedBy { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }
}

public sealed record OperationAuditRow
{
    public Guid OperationId { get; init; }
    public string OperationType { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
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
