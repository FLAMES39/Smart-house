namespace SmartHouse.Modules.Execution.Models;

public sealed record CompletionVerificationAuditItem
{
    public long AutoNumber { get; init; }
    public string CommandCode { get; init; } = string.Empty;
    public string? PreviousState { get; init; }
    public string NewState { get; init; } = string.Empty;
    public decimal? PreviousProgress { get; init; }
    public decimal? NewProgress { get; init; }
    public long? PreviousVersion { get; init; }
    public long NewVersion { get; init; }
    public string PerformedByUserId { get; init; } = string.Empty;
    public DateTime PerformedAtUtc { get; init; }
    public string Comment { get; init; } = string.Empty;
}
