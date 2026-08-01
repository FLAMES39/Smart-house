namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionVerificationDetails
{
    public TaskCompletionVerificationQueueItem Submission { get; init; }= new();
    public IReadOnlyList<CompletionVerificationAssignmentItem> Assignments{get;init;} = Array.Empty<CompletionVerificationAssignmentItem>();
    public IReadOnlyList<CompletionVerificationAuditItem> AuditTrail{get;init;} = Array.Empty<CompletionVerificationAuditItem>();
}
