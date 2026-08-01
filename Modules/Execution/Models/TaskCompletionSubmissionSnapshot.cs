namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionSubmissionSnapshot
{
    public Guid SubmissionCommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public decimal PreviousProgress { get; init; }
    public decimal SubmittedProgress { get; init; }
    public long PreviousVersion { get; init; }
    public long SubmittedVersion { get; init; }
    public string SubmittedByUserId { get; init; } = string.Empty;
    public DateTime SubmittedAtUtc { get; init; }
    public string SubmissionComment { get; init; } = string.Empty;
}
