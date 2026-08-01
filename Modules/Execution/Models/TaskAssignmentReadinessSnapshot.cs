namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskAssignmentReadinessSnapshot
{
    public long AutoNumber { get; init; }
    public int ResourceId { get; init; }
    public decimal Unit { get; init; }
    public bool IsActive { get; init; }
    public string AllocationStatus { get; init; } = string.Empty;
}
