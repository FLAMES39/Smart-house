namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskCompletionVerificationQueueResult
{
    public string? ActiveProjectCode { get; init; }
    public bool IsAllProjects { get; init; }
    public IReadOnlyList<TaskCompletionVerificationQueueItem> Items { get; init; }
        = Array.Empty<TaskCompletionVerificationQueueItem>();
}
