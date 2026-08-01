using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Readiness;

namespace SmartHouse.Modules.Execution.Policies;

public interface ITaskProgressPolicy
{
    TaskProgressPolicyResult Evaluate(
        TaskProgressOperation operation,
        TaskProgressSnapshot task,
        TaskExecutionRecord executionState,
        bool isParentTask,
        decimal proposedProgress,
        decimal proposedWork,
        string? notes,
        IReadOnlyList<TaskAssignmentReadinessSnapshot> assignments,
        TaskDependencyParseResult dependencyDefinition,
        IReadOnlyList<TaskDependencySnapshot> predecessorTasks);
}
