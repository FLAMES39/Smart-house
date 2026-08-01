using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Readiness;

namespace SmartHouse.Modules.Execution.Policies;

public sealed class TaskProgressPolicy : ITaskProgressPolicy
{
    private const int MaximumNotesLength = 4000;
    private const decimal MaximumReasonableWork = 1_000_000_000m;

    public TaskProgressPolicyResult Evaluate(
        TaskProgressOperation operation,
        TaskProgressSnapshot task,
        TaskExecutionRecord executionState,
        bool isParentTask,
        decimal proposedProgress,
        decimal proposedWork,
        string? notes,
        IReadOnlyList<TaskAssignmentReadinessSnapshot> assignments,
        TaskDependencyParseResult dependencyDefinition,
        IReadOnlyList<TaskDependencySnapshot> predecessorTasks)
    {
        ArgumentNullException.ThrowIfNull(task);
        ArgumentNullException.ThrowIfNull(executionState);
        ArgumentNullException.ThrowIfNull(assignments);
        ArgumentNullException.ThrowIfNull(dependencyDefinition);
        ArgumentNullException.ThrowIfNull(predecessorTasks);

        var issues = new List<ExecutionValidationIssue>();
        var normalizedNotes = notes?.Trim() ?? string.Empty;
        var normalizedProgress = decimal.Round(
            Math.Clamp(proposedProgress, 0m, 100m),
            4,
            MidpointRounding.AwayFromZero);
        var normalizedWork = decimal.Round(
            Math.Max(0m, proposedWork),
            4,
            MidpointRounding.AwayFromZero);

        ValidateState(operation, executionState, issues);
        ValidateTaskType(isParentTask, issues);
        ValidateProgress(operation, task, normalizedProgress, issues);
        ValidateWork(proposedWork, normalizedWork, issues);
        ValidateNotes(normalizedNotes, issues);
        ValidateSchedule(task, issues);

        if (operation != TaskProgressOperation.VerifyCompletion)
            ValidateAssignments(assignments, issues);

        ValidateDependencies(
            operation,
            task,
            dependencyDefinition,
            predecessorTasks,
            issues);

        return new TaskProgressPolicyResult
        {
            IsAllowed = issues.All(issue => !issue.IsBlocking),
            NormalizedProgress = normalizedProgress,
            NormalizedWork = normalizedWork,
            NormalizedNotes = normalizedNotes,
            Issues = issues
        };
    }

    private static void ValidateState(
        TaskProgressOperation operation,
        TaskExecutionRecord executionState,
        ICollection<ExecutionValidationIssue> issues)
    {
        var valid = operation switch
        {
            TaskProgressOperation.RecordProgress =>
                executionState.State == TaskExecutionState.Executing,

            TaskProgressOperation.SubmitForVerification =>
                executionState.State == TaskExecutionState.Executing,

            TaskProgressOperation.VerifyCompletion =>
                executionState.State == TaskExecutionState.Verifying,

            _ => false
        };

        if (valid)
            return;

        AddBlocking(
            issues,
            "PROGRESS.INVALID_STATE",
            "Execution State",
            operation switch
            {
                TaskProgressOperation.RecordProgress =>
                    $"Progress can only be recorded while the task is Executing. Current state: {executionState.State}.",

                TaskProgressOperation.SubmitForVerification =>
                    $"Only an Executing task can be submitted for verification. Current state: {executionState.State}.",

                TaskProgressOperation.VerifyCompletion =>
                    $"Only a task in Verifying state can be completed. Current state: {executionState.State}.",

                _ => "The requested progress operation is not supported."
            });
    }

    private static void ValidateTaskType(
        bool isParentTask,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (!isParentTask)
            return;

        AddBlocking(
            issues,
            "PROGRESS.PARENT_TASK_PROTECTED",
            "Task Type",
            "Roll-up tasks are calculated from their child tasks and cannot receive direct progress updates.");
    }

    private static void ValidateProgress(
        TaskProgressOperation operation,
        TaskProgressSnapshot task,
        decimal proposedProgress,
        ICollection<ExecutionValidationIssue> issues)
    {
        switch (operation)
        {
            case TaskProgressOperation.RecordProgress:
                if (proposedProgress <= task.Progress)
                {
                    AddBlocking(
                        issues,
                        "PROGRESS.MUST_INCREASE",
                        "Progress",
                        $"New progress must be greater than the current {task.Progress:0.####}%.");
                }

                if (proposedProgress >= 100m)
                {
                    AddBlocking(
                        issues,
                        "PROGRESS.USE_VERIFICATION_SUBMISSION",
                        "Progress",
                        "Use Submit for Verification when the task reaches 100%.");
                }
                break;

            case TaskProgressOperation.SubmitForVerification:
                if (task.Progress >= 100m)
                {
                    AddBlocking(
                        issues,
                        "PROGRESS.ALREADY_AT_100",
                        "Progress",
                        "The task is already at 100%.");
                }

                if (proposedProgress != 100m)
                {
                    AddBlocking(
                        issues,
                        "PROGRESS.VERIFICATION_REQUIRES_100",
                        "Progress",
                        "Submission for verification requires exactly 100% progress.");
                }
                break;

            case TaskProgressOperation.VerifyCompletion:
                if (task.Progress != 100m)
                {
                    AddBlocking(
                        issues,
                        "PROGRESS.COMPLETION_REQUIRES_100",
                        "Progress",
                        $"Completion verification requires 100% recorded progress. Current progress: {task.Progress:0.####}%.");
                }
                break;
        }
    }

    private static void ValidateWork(
        decimal proposedWork,
        decimal normalizedWork,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (proposedWork < 0m)
        {
            AddBlocking(
                issues,
                "PROGRESS.WORK_NEGATIVE",
                "Work",
                "Work cannot be negative.");
        }

        if (normalizedWork > MaximumReasonableWork)
        {
            AddBlocking(
                issues,
                "PROGRESS.WORK_EXCESSIVE",
                "Work",
                "The submitted work value is outside the supported range.");
        }
    }

    private static void ValidateNotes(
        string notes,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (notes.Length <= MaximumNotesLength)
            return;

        AddBlocking(
            issues,
            "PROGRESS.NOTES_TOO_LONG",
            "Notes",
            $"Notes cannot exceed {MaximumNotesLength:N0} characters.");
    }

    private static void ValidateSchedule(
        TaskProgressSnapshot task,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (task.StartDate.HasValue &&
            task.EndDate.HasValue &&
            task.StartDate.Value.Date <= task.EndDate.Value.Date)
        {
            return;
        }

        AddBlocking(
            issues,
            "PROGRESS.SCHEDULE_INVALID",
            "Schedule",
            "The task must have valid start and finish dates before progress can be recorded.");
    }

    private static void ValidateAssignments(
        IReadOnlyList<TaskAssignmentReadinessSnapshot> assignments,
        ICollection<ExecutionValidationIssue> issues)
    {
        var active = assignments
            .Where(item =>
                item.IsActive &&
                item.ResourceId > 0 &&
                item.Unit > 0m &&
                string.Equals(
                    item.AllocationStatus,
                    "Active",
                    StringComparison.OrdinalIgnoreCase))
            .ToArray();

        if (active.Select(item => item.ResourceId).Distinct().Any())
        {
            var duplicateResources = active
                .GroupBy(item => item.ResourceId)
                .Where(group => group.Count() > 1)
                .Select(group => group.Key)
                .ToArray();

            if (duplicateResources.Length > 0)
            {
                issues.Add(new ExecutionValidationIssue
                {
                    Code = "PROGRESS.DUPLICATE_ACTIVE_ASSIGNMENTS",
                    Dimension = "Resources",
                    Message =
                        $"Duplicate active allocations exist for resource(s): {string.Join(", ", duplicateResources)}. " +
                        "The command will count each resource only once.",
                    IsBlocking = false
                });
            }

            return;
        }

        AddBlocking(
            issues,
            "PROGRESS.ACTIVE_ASSIGNMENT_REQUIRED",
            "Resources",
            "At least one active resource allocation with units greater than zero is required.");
    }

    private static void ValidateDependencies(
        TaskProgressOperation operation,
        TaskProgressSnapshot task,
        TaskDependencyParseResult definition,
        IReadOnlyList<TaskDependencySnapshot> predecessors,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (!definition.IsValid)
        {
            AddBlocking(
                issues,
                "PROGRESS.DEPENDENCY_FORMAT_INVALID",
                "Dependencies",
                $"Invalid predecessor definition(s): {string.Join(", ", definition.InvalidTokens)}.");
        }

        var predecessorMap = predecessors
            .GroupBy(item => item.TaskId)
            .ToDictionary(group => group.Key, group => group.First());

        foreach (var dependency in definition.Dependencies)
        {
            if (!predecessorMap.TryGetValue(dependency.TaskId, out var predecessor))
            {
                AddBlocking(
                    issues,
                    "PROGRESS.DEPENDENCY_NOT_FOUND",
                    "Dependencies",
                    $"Predecessor task {dependency.TaskId} was not found.");
                continue;
            }

            var progressReady = dependency.Code switch
            {
                "FS" => predecessor.Progress >= 100m,
                "SS" => predecessor.Progress > 0m,
                "SF" => predecessor.Progress > 0m,
                "FF" => operation == TaskProgressOperation.RecordProgress
                    ? true
                    : predecessor.Progress >= 100m,
                _ => false
            };

            if (!progressReady)
            {
                AddBlocking(
                    issues,
                    "PROGRESS.DEPENDENCY_NOT_READY",
                    "Dependencies",
                    dependency.Code switch
                    {
                        "FS" => $"Predecessor task {dependency.TaskId} must be complete.",
                        "SS" or "SF" => $"Predecessor task {dependency.TaskId} must have started.",
                        "FF" => $"Predecessor task {dependency.TaskId} must be complete before verification.",
                        _ => $"Predecessor task {dependency.TaskId} does not satisfy its execution rule."
                    });
            }

            ValidateDependencyDates(task, predecessor, dependency, issues);
        }
    }

    private static void ValidateDependencyDates(
        TaskProgressSnapshot task,
        TaskDependencySnapshot predecessor,
        ParsedTaskDependency dependency,
        ICollection<ExecutionValidationIssue> issues)
    {
        if (!task.StartDate.HasValue ||
            !task.EndDate.HasValue ||
            !predecessor.StartDate.HasValue ||
            !predecessor.EndDate.HasValue)
        {
            AddBlocking(
                issues,
                "PROGRESS.DEPENDENCY_DATES_MISSING",
                "Dependencies",
                $"Dependency {dependency.TaskId}{dependency.Code} cannot be validated because schedule dates are missing.");
            return;
        }

        var selectedStart = task.StartDate.Value.Date;
        var selectedEnd = task.EndDate.Value.Date;
        var predecessorStart = predecessor.StartDate.Value.Date;
        var predecessorEnd = predecessor.EndDate.Value.Date;

        var valid = dependency.Code switch
        {
            "FS" => (selectedStart - predecessorEnd.AddDays(1)).Days == dependency.Offset,
            "SS" => (selectedStart - predecessorStart).Days == dependency.Offset,
            "FF" => (selectedEnd - predecessorEnd).Days == dependency.Offset,
            "SF" => (predecessorStart - selectedEnd.AddDays(1)).Days == dependency.Offset,
            _ => false
        };

        if (valid)
            return;

        AddBlocking(
            issues,
            "PROGRESS.DEPENDENCY_DATES_INVALID",
            "Dependencies",
            $"Task dates do not satisfy dependency {dependency.TaskId}{dependency.Code}{FormatOffset(dependency.Offset)}.");
    }

    private static string FormatOffset(int offset) => offset switch
    {
        > 0 => $"+{offset}",
        < 0 => offset.ToString(),
        _ => string.Empty
    };

    private static void AddBlocking(
        ICollection<ExecutionValidationIssue> issues,
        string code,
        string dimension,
        string message)
    {
        issues.Add(new ExecutionValidationIssue
        {
            Code = code,
            Dimension = dimension,
            Message = message,
            IsBlocking = true
        });
    }
}
