using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Policies;

public sealed class TaskResumePolicy : ITaskResumePolicy
{
    public IReadOnlyList<ExecutionValidationIssue> Evaluate(
        TaskLifecycleTaskSnapshot task,
        IReadOnlyList<TaskAssignmentReadinessSnapshot> assignments,
        IReadOnlyList<ParsedTaskDependency> dependencies,
        IReadOnlyList<TaskDependencySnapshot> predecessors)
    {
        var issues = new List<ExecutionValidationIssue>();

        if (task.StartDate.HasValue && task.EndDate.HasValue && task.StartDate > task.EndDate)
            Add(issues, "RESUME.SCHEDULE_INVALID", "Schedule", "Task start date cannot be after the finish date.");

        if (!assignments.Any(a => a.IsActive && a.Unit > 0m &&
            string.Equals(a.AllocationStatus, "Active", StringComparison.OrdinalIgnoreCase)))
        {
            Add(issues, "RESUME.ACTIVE_ASSIGNMENT_REQUIRED", "Resources", "At least one active resource assignment with units greater than zero is required.");
        }

        var predecessorMap = predecessors.ToDictionary(x => x.TaskId);
        foreach (var dependency in dependencies)
        {
            if (!predecessorMap.TryGetValue(dependency.TaskId, out var predecessor))
            {
                Add(issues, "RESUME.DEPENDENCY_NOT_FOUND", "Dependencies", $"Predecessor task {dependency.TaskId} was not found.");
                continue;
            }

            var satisfied = dependency.Code switch
            {
                "FS" or "FF" => predecessor.Progress >= 100m,
                "SS" or "SF" => predecessor.Progress > 0m,
                _ => false
            };

            if (!satisfied)
            {
                Add(issues, "RESUME.DEPENDENCY_BLOCKED", "Dependencies",
                    $"Dependency {dependency.OriginalToken} is not satisfied by {predecessor.Name} ({predecessor.Progress:0.##}%).");
            }
        }

        return issues;
    }

    private static void Add(ICollection<ExecutionValidationIssue> issues,
        string code, string dimension, string message) =>
        issues.Add(new ExecutionValidationIssue
        {
            Code = code,
            Dimension = dimension,
            Message = message,
            IsBlocking = true
        });
}
