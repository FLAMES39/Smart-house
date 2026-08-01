namespace SmartHouse.Modules.Execution.Models;

public sealed record CompletionVerificationAssignmentItem
{
    public int ResourceId { get; init; }
    public string ResourceName { get; init; } = string.Empty;
    public decimal Unit { get; init; }
    public string AllocationStatus { get; init; } = string.Empty;
}
