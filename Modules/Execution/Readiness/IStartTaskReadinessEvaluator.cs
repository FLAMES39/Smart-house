using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Readiness
{
    public interface IStartTaskReadinessEvaluator
    {
        TaskReadinessAssessment Evaluate(TaskExecutionTaskSnapshot task,bool isParentTask,IReadOnlyList<TaskAssignmentSnapshot> assignments,TaskDependencyParseResult dependencyDefinition,IReadOnlyList<TaskDependencySnapshot> predecessorTasks);
    }
}
