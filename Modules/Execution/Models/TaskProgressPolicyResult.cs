namespace SmartHouse.Modules.Execution.Models;

public enum TaskProgressOperation
{
    RecordProgress = 10,
    SubmitForVerification = 20,
    VerifyCompletion = 30
}

public sealed record TaskProgressPolicyResult
{
    public bool IsAllowed { get; init; }
    public decimal NormalizedProgress { get; init; }
    public decimal NormalizedWork { get; init; }
    public string NormalizedNotes { get; init; } = string.Empty;

    public IReadOnlyList<ExecutionValidationIssue> Issues { get; init; }
        = Array.Empty<ExecutionValidationIssue>();

    public IReadOnlyList<ExecutionValidationIssue> BlockingIssues =>
        Issues.Where(issue => issue.IsBlocking).ToArray();
}
