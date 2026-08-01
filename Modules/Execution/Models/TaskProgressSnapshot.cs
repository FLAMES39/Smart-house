namespace SmartHouse.Modules.Execution.Models;

public sealed record TaskProgressSnapshot
{
    public string ProjectCode { get; init; } = string.Empty;
    public int TaskId { get; init; }
    public string Name { get; init; } = string.Empty;
    public int? ParentTaskId { get; init; }
    public string? Predecessor { get; init; }

    public decimal Progress { get; init; }
    public decimal Work { get; init; }
    public decimal Duration { get; init; }

    public DateTime? StartDate { get; init; }
    public DateTime? EndDate { get; init; }

    public string Notes { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
}
