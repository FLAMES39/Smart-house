using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Readiness;

public sealed class StartTaskReadinessEvaluator
    : IStartTaskReadinessEvaluator
{
    private const decimal TaskWeight = 20m;
    private const decimal ScheduleWeight = 25m;
    private const decimal ResourceWeight = 25m;
    private const decimal DependencyWeight = 30m;

    public TaskReadinessAssessment Evaluate(
        TaskExecutionTaskSnapshot task,
        bool isParentTask,
        IReadOnlyList<TaskAssignmentSnapshot> assignments,
        TaskDependencyParseResult dependencyDefinition,
        IReadOnlyList<TaskDependencySnapshot> predecessorTasks)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(dependencyDefinition);
        ArgumentNullException.ThrowIfNull(predecessorTasks);

        var dimensions = new List<ReadinessDimensionResult>();
        var issues = new List<ExecutionValidationIssue>();

        EvaluateTask(task, isParentTask, dimensions, issues);
        EvaluateSchedule(task, dimensions, issues);
        EvaluateResources(assignments, dimensions, issues);
        EvaluateDependencies(
            task,
            dependencyDefinition,
            predecessorTasks,
            dimensions,
            issues);

        var weightedScore = dimensions.Sum(
            dimension =>
                dimension.Weight * dimension.Score / 100m);

        var mandatoryFailure = dimensions.Any(
            dimension =>
                dimension.IsMandatory && !dimension.Passed);

        return new TaskReadinessAssessment
        {
            Score = Math.Clamp(weightedScore, 0m, 100m),
            IsReady = !mandatoryFailure,
            HasMandatoryFailure = mandatoryFailure,
            Dimensions = dimensions,
            Issues = issues
        };
    }

    private static void EvaluateTask(
        TaskExecutionTaskSnapshot task,
        bool isParentTask,
        ICollection<ReadinessDimensionResult> dimensions,
        ICollection<ExecutionValidationIssue> issues)
    {
        var passed = true;
        var messages = new List<string>();

        if (isParentTask)
        {
            passed = false;
            messages.Add(
                "Roll-up tasks cannot be started directly.");
        }

        if (task.Progress > 0)
        {
            passed = false;
            messages.Add(
                $"The task already has {task.Progress:0.##}% progress.");
        }

        if (!passed)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "READINESS.TASK_INVALID",
                Dimension = "Task",
                Message = string.Join(" ", messages)
            });
        }

        dimensions.Add(new ReadinessDimensionResult
        {
            Code = "TASK",
            Name = "Task Eligibility",
            Weight = TaskWeight,
            Score = passed ? 100m : 0m,
            Passed = passed,
            Message = passed
                ? "The task is eligible to begin execution."
                : string.Join(" ", messages)
        });
    }

    private static void EvaluateSchedule(
        TaskExecutionTaskSnapshot task,
        ICollection<ReadinessDimensionResult> dimensions,
        ICollection<ExecutionValidationIssue> issues)
    {
        var passed =
            task.StartDate.HasValue &&
            task.EndDate.HasValue &&
            task.StartDate.Value.Date <= task.EndDate.Value.Date;

        var message = passed
            ? "The task schedule is valid."
            : "A valid start date and finish date are required, and the start date must not be after the finish date.";

        if (!passed)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "READINESS.SCHEDULE_INVALID",
                Dimension = "Schedule",
                Message = message
            });
        }

        dimensions.Add(new ReadinessDimensionResult
        {
            Code = "SCHEDULE",
            Name = "Schedule Readiness",
            Weight = ScheduleWeight,
            Score = passed ? 100m : 0m,
            Passed = passed,
            Message = message
        });
    }

    private static void EvaluateResources(
        IReadOnlyList<TaskAssignmentSnapshot> assignments,
        ICollection<ReadinessDimensionResult> dimensions,
        ICollection<ExecutionValidationIssue> issues)
    {
        var activeAssignments = assignments
            .Where(assignment =>
                assignment.IsActive &&
                assignment.ResourceId > 0 &&
                assignment.Unit > 0 &&
                string.Equals(
                    assignment.AllocationStatus,
                    "Active",
                    StringComparison.OrdinalIgnoreCase))
            .ToList();

        var resourceCount = activeAssignments
            .Select(assignment => assignment.ResourceId)
            .Distinct()
            .Count();

        var assignedUnits = activeAssignments.Sum(
            assignment => assignment.Unit);

        var passed = resourceCount > 0 && assignedUnits > 0;

        var message = passed
            ? $"{resourceCount} active resource(s) provide {assignedUnits:0.##}% assigned units."
            : "At least one active resource allocation with units greater than zero is required.";

        if (!passed)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "READINESS.RESOURCES_MISSING",
                Dimension = "Resources",
                Message = message
            });
        }

        dimensions.Add(new ReadinessDimensionResult
        {
            Code = "RESOURCES",
            Name = "Resource Readiness",
            Weight = ResourceWeight,
            Score = passed ? 100m : 0m,
            Passed = passed,
            Message = message
        });
    }

    private static void EvaluateDependencies(
        TaskExecutionTaskSnapshot task,
        TaskDependencyParseResult dependencyDefinition,
        IReadOnlyList<TaskDependencySnapshot> predecessorTasks,
        ICollection<ReadinessDimensionResult> dimensions,
        ICollection<ExecutionValidationIssue> issues)
    {
        var dependencyMessages = new List<string>();

        if (!dependencyDefinition.IsValid)
        {
            dependencyMessages.Add(
                $"Invalid predecessor definition(s): {string.Join(", ", dependencyDefinition.InvalidTokens)}.");
        }

        var predecessorMap = predecessorTasks
            .GroupBy(predecessor => predecessor.TaskId)
            .ToDictionary(
                group => group.Key,
                group => group.First());

        foreach (var dependency in dependencyDefinition.Dependencies)
        {
            if (!predecessorMap.TryGetValue(
                    dependency.TaskId,
                    out var predecessor))
            {
                dependencyMessages.Add(
                    $"Predecessor task {dependency.TaskId} was not found.");
                continue;
            }

            var progressReady = dependency.Code switch
            {
                "FS" => predecessor.Progress >= 100m,
                "SS" => predecessor.Progress > 1m,
                "SF" => predecessor.Progress > 1m,

                // FF does not prevent a task from starting.
                // It controls final completion.
                "FF" => true,

                _ => false
            };

            if (!progressReady)
            {
                dependencyMessages.Add(
                    dependency.Code switch
                    {
                        "FS" =>
                            $"Task {dependency.TaskId} must be 100% complete.",

                        "SS" or "SF" =>
                            $"Task {dependency.TaskId} must have started.",

                        _ =>
                            $"Task {dependency.TaskId} does not satisfy its dependency rule."
                    });
            }

            ValidateDependencyDates(
                task,
                predecessor,
                dependency,
                dependencyMessages);
        }

        var passed = dependencyMessages.Count == 0;

        var message = passed
            ? dependencyDefinition.Dependencies.Count == 0
                ? "The task has no predecessor dependencies."
                : "All predecessor progress and date conditions are satisfied."
            : string.Join(" ", dependencyMessages);

        if (!passed)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "READINESS.DEPENDENCY_BLOCKED",
                Dimension = "Dependencies",
                Message = message
            });
        }

        dimensions.Add(new ReadinessDimensionResult
        {
            Code = "DEPENDENCIES",
            Name = "Dependency Readiness",
            Weight = DependencyWeight,
            Score = passed ? 100m : 0m,
            Passed = passed,
            Message = message
        });
    }

    private static void ValidateDependencyDates(
        TaskExecutionTaskSnapshot task,
        TaskDependencySnapshot predecessor,
        ParsedTaskDependency dependency,
        ICollection<string> messages)
    {
        if (!task.StartDate.HasValue ||
            !task.EndDate.HasValue ||
            !predecessor.StartDate.HasValue ||
            !predecessor.EndDate.HasValue)
        {
            messages.Add(
                $"Task {dependency.TaskId} does not have enough schedule information to validate the {dependency.Code} dependency.");
            return;
        }

        var selectedStart = task.StartDate.Value.Date;
        var selectedEnd = task.EndDate.Value.Date;
        var predecessorStart = predecessor.StartDate.Value.Date;
        var predecessorEnd = predecessor.EndDate.Value.Date;

        var isValid = dependency.Code switch
        {
            "FS" =>
                (selectedStart - predecessorEnd.AddDays(1)).Days ==
                dependency.Offset,

            "SS" =>
                (selectedStart - predecessorStart).Days ==
                dependency.Offset,

            "FF" =>
                (selectedEnd - predecessorEnd).Days ==
                dependency.Offset,

            "SF" =>
                (predecessorStart - selectedEnd.AddDays(1)).Days ==
                dependency.Offset,

            _ => false
        };

        if (!isValid)
        {
            messages.Add(
                $"Task dates do not satisfy dependency {dependency.TaskId}{dependency.Code}{FormatOffset(dependency.Offset)}.");
        }
    }

    private static string FormatOffset(int offset) => offset switch
    {
        > 0 => $"+{offset}",
        < 0 => offset.ToString(),
        _ => string.Empty
    };
}