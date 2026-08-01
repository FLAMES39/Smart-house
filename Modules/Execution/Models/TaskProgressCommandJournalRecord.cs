namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskProgressCommandJournalRecord
{
    public Guid CommandId { get; init; }
    public string CommandStatus { get; init; } = string.Empty;
    public string? ResultJson { get; init; }
}

public sealed record TaskProgressCommandEnvelope
{
    public Guid CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string CommandCode { get; init; } = string.Empty;
    public long ExpectedVersion { get; init; }
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public string Source { get; init; } = string.Empty;
    public string? Comment { get; init; }
    public string RequestJson { get; init; } = string.Empty;
}
