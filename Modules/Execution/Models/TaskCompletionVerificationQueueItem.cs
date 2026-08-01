namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionVerificationQueueItem
{
    public Guid SubmissionCommandId { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string TaskName { get; init; } = string.Empty;
    public string Priority { get; init; } = string.Empty;
    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }
    public decimal Progress { get; init; }
    public decimal Work { get; init; }
    public long ExecutionVersion { get; init; }
    public string SubmittedByUserId { get; init; } = string.Empty;
    public DateTime SubmittedAtUtc { get; init; }
    public string SubmissionComment { get; init; } = string.Empty;
    public string ProgressNotes { get; init; } = string.Empty;
    public int AssignedResourceCount { get; init; }
    public decimal AssignedUnits { get; init; }
    public int DependencyCount { get; init; }
    public int AgeDays => Math.Max(0,(DateTime.UtcNow.Date - SubmittedAtUtc.Date).Days);
    public bool IsPastTaskFinishDate =>EndDate.HasValue && EndDate.Value.Date < DateTime.UtcNow.Date;
}
