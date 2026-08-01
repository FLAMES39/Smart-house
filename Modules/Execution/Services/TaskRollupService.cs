using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskRollupService : ITaskRollupService
{
    private const int MaximumHierarchyDepth = 50;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly ITaskProgressRepository _repository;

    public TaskRollupService(ITaskProgressRepository repository)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<(IReadOnlyList<ParentRollupResult> Parents, ProjectProgressResult Project)>
        RecalculateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int changedTaskId,
            Guid commandId,
            Guid correlationId,
            string userId,
            string source,
            DateTime occurredAtUtc,
            CancellationToken cancellationToken)
    {
        var changedNode = await _repository.GetHierarchyNodeForUpdateAsync(
            connection,
            transaction,
            projectCode,
            changedTaskId,
            cancellationToken);

        if (changedNode is null)
        {
            throw new InvalidOperationException(
                $"Task {projectCode}/{changedTaskId} disappeared during roll-up.");
        }

        var results = new List<ParentRollupResult>();
        var visited = new HashSet<int> { changedTaskId };
        var parentTaskId = changedNode.ParentTaskId;
        var depth = 0;

        while (parentTaskId.HasValue)
        {
            cancellationToken.ThrowIfCancellationRequested();

            depth++;
            if (depth > MaximumHierarchyDepth)
            {
                throw new InvalidOperationException(
                    $"Task hierarchy exceeded the supported depth of {MaximumHierarchyDepth}.");
            }

            if (!visited.Add(parentTaskId.Value))
            {
                throw new InvalidOperationException(
                    $"A circular task hierarchy was detected at task {parentTaskId.Value}.");
            }

            var parent = await _repository.GetHierarchyNodeForUpdateAsync(
                connection,
                transaction,
                projectCode,
                parentTaskId.Value,
                cancellationToken);

            if (parent is null)
            {
                throw new InvalidOperationException(
                    $"Parent task {parentTaskId.Value} does not exist.");
            }

            var children = await _repository.GetChildHierarchyNodesForUpdateAsync(
                connection,
                transaction,
                projectCode,
                parent.TaskId,
                cancellationToken);

            if (children.Count == 0)
            {
                throw new InvalidOperationException(
                    $"Task {parent.TaskId} is marked as a parent but has no children.");
            }

            var aggregate = CalculateAggregate(children);

            var updatedRows = await _repository.UpdateParentTaskRollupAsync(
                connection,
                transaction,
                projectCode,
                parent.TaskId,
                aggregate.Progress,
                aggregate.Work,
                aggregate.Duration,
                aggregate.StartDate,
                aggregate.EndDate,
                aggregate.LegacyStatus,
                cancellationToken);

            if (updatedRows != 1)
            {
                throw new InvalidOperationException(
                    $"Parent task {parent.TaskId} could not be updated.");
            }

            var newVersion = parent.ExecutionVersion + 1;

            var stateRows = await _repository.UpdateExecutionStateAsync(
                connection,
                transaction,
                projectCode,
                parent.TaskId,
                parent.ExecutionVersion,
                aggregate.State,
                aggregate.Phase,
                aggregate.VerificationStatus,
                commandId,
                ExecutionCommandCodes.RecalculateParentRollup,
                userId,
                occurredAtUtc,
                cancellationToken);

            if (stateRows != 1)
            {
                throw new InvalidOperationException(
                    $"Parent task {parent.TaskId} changed concurrently.");
            }

            var result = new ParentRollupResult
            {
                TaskId = parent.TaskId,
                ParentTaskId = parent.ParentTaskId,
                PreviousProgress = parent.Progress,
                CurrentProgress = aggregate.Progress,
                Work = aggregate.Work,
                Duration = aggregate.Duration,
                StartDate = aggregate.StartDate,
                EndDate = aggregate.EndDate,
                PreviousState = parent.ExecutionState,
                CurrentState = aggregate.State,
                PreviousVersion = parent.ExecutionVersion,
                CurrentVersion = newVersion
            };

            await _repository.InsertExecutionHistoryAsync(
                connection,
                transaction,
                Guid.NewGuid(),
                commandId,
                correlationId,
                projectCode,
                parent.TaskId,
                ExecutionCommandCodes.RecalculateParentRollup,
                parent.ExecutionState,
                aggregate.State,
                parent.ExecutionPhase,
                aggregate.Phase,
                parent.Progress,
                aggregate.Progress,
                parent.ExecutionVersion,
                newVersion,
                userId,
                occurredAtUtc,
                source,
                "Parent roll-up recalculated from child-task execution data.",
                JsonSerializer.Serialize(result, JsonOptions),
                cancellationToken);

            results.Add(result);
            parentTaskId = parent.ParentTaskId;
        }

        var project = await RecalculateProjectAsync(
            connection,
            transaction,
            projectCode,
            cancellationToken);

        return (results, project);
    }

    private async Task<ProjectProgressResult> RecalculateProjectAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        CancellationToken cancellationToken)
    {
        var previous = await _repository.GetProjectProgressForUpdateAsync(
            connection,
            transaction,
            projectCode,
            cancellationToken);

        var topLevelTasks =
            await _repository.GetTopLevelHierarchyNodesForUpdateAsync(
                connection,
                transaction,
                projectCode,
                cancellationToken);

        var current = topLevelTasks.Count == 0
            ? 0m
            : CalculateWeightedProgress(topLevelTasks);

        var affected = await _repository.UpdateProjectProgressAsync(
            connection,
            transaction,
            projectCode,
            current,
            cancellationToken);

        if (affected != 1)
        {
            throw new InvalidOperationException(
                $"Project {projectCode} could not be updated.");
        }

        return new ProjectProgressResult
        {
            ProjectCode = projectCode,
            PreviousProgress = previous,
            CurrentProgress = current,
            TopLevelTaskCount = topLevelTasks.Count
        };
    }

    private static RollupAggregate CalculateAggregate(
        IReadOnlyList<TaskHierarchyNode> children)
    {
        var progress = CalculateWeightedProgress(children);
        var work = children.Sum(item => Math.Max(0m, item.Work));

        var startDate = children
            .Where(item => item.StartDate.HasValue)
            .Select(item => item.StartDate!.Value.Date)
            .DefaultIfEmpty()
            .Min();

        var endDate = children
            .Where(item => item.EndDate.HasValue)
            .Select(item => item.EndDate!.Value.Date)
            .DefaultIfEmpty()
            .Max();

        DateTime? normalizedStart = startDate == default ? null : startDate;
        DateTime? normalizedEnd = endDate == default ? null : endDate;

        var duration =
            normalizedStart.HasValue && normalizedEnd.HasValue
                ? Math.Max(
                    0m,
                    (decimal)(normalizedEnd.Value - normalizedStart.Value)
                        .TotalDays + 1m)
                : children.Sum(item => Math.Max(0m, item.Duration));

        var allCompleted = children.All(
            item => item.ExecutionState == TaskExecutionState.Completed);

        var anyVerifying = children.Any(
            item => item.ExecutionState == TaskExecutionState.Verifying);

        var anyExecution = children.Any(
            item =>
                item.Progress > 0m ||
                item.ExecutionState is
                    TaskExecutionState.Executing or
                    TaskExecutionState.Paused or
                    TaskExecutionState.Blocked or
                    TaskExecutionState.Verifying or
                    TaskExecutionState.Completed);

        var state = allCompleted
            ? TaskExecutionState.Completed
            : anyVerifying && progress >= 100m
                ? TaskExecutionState.Verifying
                : anyExecution
                    ? TaskExecutionState.Executing
                    : TaskExecutionState.Prepared;

        var phase = state switch
        {
            TaskExecutionState.Prepared =>
                TaskExecutionPhase.Readiness,

            TaskExecutionState.Verifying =>
                TaskExecutionPhase.Verification,

            TaskExecutionState.Completed =>
                TaskExecutionPhase.Closure,

            _ =>
                TaskExecutionPhase.Delivery
        };

        var legacyStatus = state switch
        {
            TaskExecutionState.Completed => "Completed",
            TaskExecutionState.Verifying => "Awaiting Verification",
            TaskExecutionState.Executing => "In Progress",
            _ => "Not Started"
        };

        return new RollupAggregate(
            Progress: progress,
            Work: work,
            Duration: duration,
            StartDate: normalizedStart,
            EndDate: normalizedEnd,
            State: state,
            Phase: phase,
            LegacyStatus: legacyStatus,
            VerificationStatus:
                state == TaskExecutionState.Verifying
                    ? "Pending"
                    : state == TaskExecutionState.Completed
                        ? "Verified"
                        : null);
    }

    private static decimal CalculateWeightedProgress(
        IReadOnlyList<TaskHierarchyNode> tasks)
    {
        if (tasks.Count == 0)
            return 0m;

        var weighted = tasks
            .Select(task =>
            {
                var weight = task.Duration > 0m
                    ? task.Duration
                    : task.Work > 0m
                        ? task.Work
                        : 1m;

                return new
                {
                    Progress = Math.Clamp(task.Progress, 0m, 100m),
                    Weight = weight
                };
            })
            .ToArray();

        var totalWeight = weighted.Sum(item => item.Weight);

        if (totalWeight <= 0m)
            return decimal.Round(
                weighted.Average(item => item.Progress),
                4,
                MidpointRounding.AwayFromZero);

        return decimal.Round(
            weighted.Sum(item => item.Progress * item.Weight) / totalWeight,
            4,
            MidpointRounding.AwayFromZero);
    }

    private sealed record RollupAggregate(
        decimal Progress,
        decimal Work,
        decimal Duration,
        DateTime? StartDate,
        DateTime? EndDate,
        TaskExecutionState State,
        TaskExecutionPhase Phase,
        string LegacyStatus,
        string? VerificationStatus);
}
