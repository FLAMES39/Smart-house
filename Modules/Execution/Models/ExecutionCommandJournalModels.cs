namespace SmartHouse.Modules.Execution.Governance.Models;

public enum ExecutionCommandJournalBeginStatus
{
    Started = 0,
    ExistingCompleted = 1,
    ExistingRejected = 2,
    ExistingFailed = 3,
    ExistingProcessing = 4
}

public sealed record ExecutionCommandJournalEntry
{
    public Guid CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public Guid? CausationId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string CommandCode { get; init; } = string.Empty;
    public int ExpectedVersion { get; init; }
    public string Status { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public string Source { get; init; } = string.Empty;
    public string? Comment { get; init; }
    public string RequestJson { get; init; } = string.Empty;
    public string? ResultCode { get; init; }
    public string? ResultMessage { get; init; }
    public string? ResultJson { get; init; }
}

public sealed record BeginExecutionCommandJournalRequest
{
    public required Guid CommandId { get; init; }
    public required Guid CorrelationId { get; init; }
    public Guid? CausationId { get; init; }
    public required string ProjectCode { get; init; }
    public required int TaskId { get; init; }
    public required string CommandCode { get; init; }
    public required int ExpectedVersion { get; init; }
    public required string RequestedByUserId { get; init; }
    public required DateTime RequestedAtUtc { get; init; }
    public required string Source { get; init; }
    public string? Comment { get; init; }
    public required string RequestJson { get; init; }
}

public sealed record BeginExecutionCommandJournalResult
{
    public required ExecutionCommandJournalBeginStatus Status { get; init; }
    public required ExecutionCommandJournalEntry Entry { get; init; }
    public bool Started => Status == ExecutionCommandJournalBeginStatus.Started;
}

public sealed record CompleteExecutionCommandJournalRequest
{
    public required Guid CommandId { get; init; }
    public required string Status { get; init; }
    public required string ResultCode { get; init; }
    public required string ResultMessage { get; init; }
    public required string ResultJson { get; init; }
    public required DateTime CompletedAtUtc { get; init; }
}
