using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskResumePolicy
{
    IReadOnlyList<ExecutionValidationIssue> Evaluate(
        TaskLifecycleTaskSnapshot task,
        IReadOnlyList<TaskAssignmentReadinessSnapshot> assignments,
        IReadOnlyList<ParsedTaskDependency> dependencies,
        IReadOnlyList<TaskDependencySnapshot> predecessors);
}