using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Pages.Progresstracking.TaskStatus.Models;

public static class TaskExecutionLanes
{
    public const string Ready = "Ready";
    public const string Active = "Active";
    public const string Completed = "Completed";
}

public sealed class TaskExecutionCardModel
{
    public string CardId { get; set; } = string.Empty;
    public int TaskId { get; set; }
    public int? ProjectCode { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Lane { get; set; } = TaskExecutionLanes.Ready;
    public string Status { get; set; } = string.Empty;
    public string Priority { get; set; } = string.Empty;
    public double Progress { get; set; }
    public double Work { get; set; }
    public double Duration { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public string? ParentId { get; set; }
    public string? Predecessor { get; set; }
    public bool IsParent { get; set; }
    public bool IsDelayed { get; set; }
    public bool IsCritical { get; set; }
    public int DependencyCount { get; set; }
    public int AssignedResourceCount { get; set; }
    public IReadOnlyList<TaskResourceBadgeModel> AssignedResources { get; set; } = Array.Empty<TaskResourceBadgeModel>();
    public bool HasExecutionState { get; set; }
    public TaskExecutionState ExecutionState { get; set; } = TaskExecutionState.Prepared;
    public TaskExecutionPhase ExecutionPhase { get; set; }= TaskExecutionPhase.Readiness;
    public long ExecutionVersion { get; set; }
    public string LastExecutionCommandCode { get; set; }= string.Empty;
    public DateTime? LastExecutionChangeAtUtc { get; set; }
    public string? ExecutionBlockReason { get; set; }
    public string SearchText => string.Join(
        " ",
        new[]
        {
            CardId,
            TaskId.ToString(),
            Name,
            Status,
            Priority
        }.Concat(AssignedResources.Select(x => x.Name)));
}

public sealed class TaskResourceBadgeModel
{
    public int ResourceId { get; set; }
    public string Name { get; set; } = string.Empty;
    public string Role { get; set; } = string.Empty;
    public double Unit { get; set; }
    public string Initials { get; set; } = string.Empty;
}

public sealed class TaskDependencyViewModel
{
    public int TaskId { get; set; }
    public string TaskName { get; set; } = string.Empty;
    public string Type { get; set; } = string.Empty;
    public string Code { get; set; } = string.Empty;
    public int Offset { get; set; }
    public double Progress { get; set; }
    public string Status { get; set; } = string.Empty;
    public bool IsReady { get; set; }
    public string ReadinessMessage { get; set; } = string.Empty;
}

public sealed class TaskProgressHistoryModel
{
    public int AutoNumber { get; set; }
    public int? ProjectId { get; set; }
    public int? TaskId { get; set; }
    public string? ParentId { get; set; }
    public double Progress { get; set; }
    public double ProjectProgress { get; set; }
    public string Status { get; set; } = string.Empty;
    public double Work { get; set; }
    public DateTime? StartDate { get; set; }
    public DateTime? EndDate { get; set; }
    public double Duration { get; set; }
    public DateTime? Timestamp { get; set; }
}

public sealed class TaskProgressSavedEventArgs
{
    public int TaskId { get; init; }
    public double Progress { get; init; }
    public double Work { get; init; }
    public string Status { get; init; } = string.Empty;
}

public sealed class TaskFilterOption
{
    public string Text { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;
}
