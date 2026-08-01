using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Policies;
using SmartHouse.Modules.Execution.Readiness;
using SmartHouse.Modules.Execution.StateMachine;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskExecutionService : ITaskExecutionService
{
    private const string TaskRightCode = "taskmanagement";
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactions;
    private readonly ITaskLifecycleRepository _repository;
    private readonly ITaskResumePolicy _readinessPolicy;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly ICurrentUserService _currentUser;
    private readonly IProjectContextService _projectContext;
    private readonly PermissionHelper _permissions;
    private readonly ILogger<TaskExecutionService> _logger;

    public TaskExecutionService(
        IDatabaseTransactionRunner transactions,
        ITaskLifecycleRepository repository,
        ITaskResumePolicy readinessPolicy,
        IExecutionStateMachine stateMachine,
        ICurrentUserService currentUser,
        IProjectContextService projectContext,
        PermissionHelper permissions,
        ILogger<TaskExecutionService> logger)
    {
        _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _readinessPolicy = readinessPolicy ?? throw new ArgumentNullException(nameof(readinessPolicy));
        _stateMachine = stateMachine ?? throw new ArgumentNullException(nameof(stateMachine));
        _currentUser = currentUser ?? throw new ArgumentNullException(nameof(currentUser));
        _projectContext = projectContext ?? throw new ArgumentNullException(nameof(projectContext));
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ExecutionCommandResult> StartAsync(
        StartTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if (command.CommandId == Guid.Empty || command.TaskId <= 0 || command.ExpectedVersion <= 0)
            return Failure(command, ExecutionResultCodes.InvalidCommand,
                "A valid command ID, task ID and execution version are required.");

        var user = await _currentUser.GetCurrentUserAsync(cancellationToken);
        if (!user.IsAuthenticated || !user.HasUser)
            return Failure(command, ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");

        var project = await _projectContext.GetCurrentProjectAsync(cancellationToken);
        if (!project.HasProject || project.IsAllProjects)
            return Failure(command, ExecutionResultCodes.ProjectRequired,
                "Select a specific project before starting a task.");

        if (!await _permissions.HasPermissionAsync(TaskRightCode, UserAccessRight.Edit, cancellationToken))
            return Failure(command, ExecutionResultCodes.AccessDenied,
                "You do not have permission to start tasks.", project.ProjectId);

        var correlationId = command.CorrelationId == Guid.Empty
            ? command.CommandId
            : command.CorrelationId;

        try
        {
            return await _transactions.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existing = await _repository.GetCommandForUpdateAsync(
                        connection, transaction, command.CommandId, token);
                    if (existing is not null)
                        return ResolveExisting(command, correlationId, project.ProjectId, existing);

                    var inserted = await _repository.TryInsertCommandAsync(
                        connection,
                        transaction,
                        new TaskProgressCommandEnvelope
                        {
                            CommandId = command.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = project.ProjectId,
                            TaskId = command.TaskId,
                            CommandCode = ExecutionCommandCodes.StartTask,
                            ExpectedVersion = command.ExpectedVersion,
                            RequestedByUserId = user.UserId,
                            RequestedAtUtc = DateTime.UtcNow,
                            Source = command.Source,
                            Comment = command.Comment,
                            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
                        },
                        token);

                    if (!inserted)
                    {
                        var duplicate = await _repository.GetCommandForUpdateAsync(
                            connection, transaction, command.CommandId, token);
                        return duplicate is null
                            ? Failure(command, ExecutionResultCodes.CommandInProgress,
                                "The start command is already being processed.", project.ProjectId, correlationId)
                            : ResolveExisting(command, correlationId, project.ProjectId, duplicate);
                    }

                    var task = await _repository.GetTaskForUpdateAsync(
                        connection, transaction, project.ProjectId, command.TaskId, token);
                    if (task is null)
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.TaskNotFound,
                                "The task was not found in the current project.", project.ProjectId, correlationId), token);

                    if (await _repository.HasChildrenAsync(
                            connection, transaction, project.ProjectId, command.TaskId, token))
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.ParentTaskProtected,
                                "Roll-up tasks cannot be executed directly.", project.ProjectId, correlationId), token);

                    var execution = await _repository.GetExecutionForUpdateAsync(
                        connection, transaction, project.ProjectId, command.TaskId, token);
                    if (execution is null)
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.ExecutionStateMissing,
                                "The task execution state is missing.", project.ProjectId, correlationId), token);

                    if (execution.Version != command.ExpectedVersion)
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.ConcurrencyConflict,
                                $"The task changed after it was loaded. Expected version {command.ExpectedVersion}, current version {execution.Version}.",
                                project.ProjectId, correlationId, execution), token);

                    if (!_stateMachine.TryStart(execution.State,
                            out var targetState, out var targetPhase, out var transitionMessage))
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.InvalidState,
                                transitionMessage ?? "The task cannot be started.",
                                project.ProjectId, correlationId, execution), token);

                    var assignments = await _repository.GetAssignmentsForUpdateAsync(
                        connection, transaction, project.ProjectId, command.TaskId, token);
                    var parsed = TaskDependencyParser.Parse(task.Predecessor);
                    var issues = parsed.InvalidTokens.Select(tokenValue => new ExecutionValidationIssue
                    {
                        Code = "START.DEPENDENCY_FORMAT_INVALID",
                        Dimension = "Dependencies",
                        Message = $"Invalid predecessor definition: {tokenValue}.",
                        IsBlocking = true
                    }).ToList();

                    var predecessorIds = parsed.Dependencies.Select(x => x.TaskId).Distinct().ToArray();
                    var predecessors = await _repository.GetPredecessorsForUpdateAsync(
                        connection, transaction, project.ProjectId, predecessorIds, token);
                    issues.AddRange(_readinessPolicy.Evaluate(task, assignments, parsed.Dependencies, predecessors));

                    if (issues.Any(x => x.IsBlocking))
                        return await RejectAsync(connection, transaction,
                            Failure(command, ExecutionResultCodes.ReadinessFailed,
                                "The task is not ready to start.", project.ProjectId, correlationId, execution, issues), token);

                    var occurredAtUtc = DateTime.UtcNow;
                    var taskRows = await _repository.UpdateLegacyTaskAsync(
                        connection, transaction, project.ProjectId, command.TaskId,
                        "In Progress", null, token);
                    if (taskRows != 1)
                        throw new InvalidOperationException("The task record could not be updated.");

                    var stateRows = await _repository.UpdateLifecycleStateAsync(
                        connection, transaction, project.ProjectId, command.TaskId,
                        execution.Version, targetState, targetPhase,
                        previousOperationalState: null,
                        reasonCode: null,
                        reason: null,
                        ownerUserId: user.UserId,
                        expectedResolutionAtUtc: null,
                        verificationStatus: null,
                        blockReasonCode: null,
                        blockReason: null,
                        pausedAtUtc: null,
                        blockedAtUtc: null,
                        cancelledAtUtc: null,
                        reopenedAtUtc: null,
                        lifecycleMetadataJson: JsonSerializer.Serialize(new
                        {
                            ReadinessIssueCount = issues.Count,
                            ActiveAssignmentCount = assignments.Count(x => x.IsActive && x.Unit > 0m),
                            DependencyCount = parsed.Dependencies.Count
                        }, JsonOptions),
                        commandId: command.CommandId,
                        commandCode: ExecutionCommandCodes.StartTask,
                        userId: user.UserId,
                        changedAtUtc: occurredAtUtc,
                        cancellationToken: token);

                    if (stateRows != 1)
                        throw new InvalidOperationException("The execution state changed concurrently.");

                    var newVersion = execution.Version + 1;
                    var eventId = Guid.NewGuid();
                    await _repository.InsertHistoryAsync(
                        connection, transaction, eventId, command.CommandId, correlationId,
                        task, ExecutionCommandCodes.StartTask, execution,
                        targetState, targetPhase, task.Progress, newVersion,
                        user.UserId, occurredAtUtc, command.Source, command.Comment,
                        JsonSerializer.Serialize(new { Issues = issues }, JsonOptions), token);

                    var result = new ExecutionCommandResult
                    {
                        CommandId = command.CommandId,
                        CorrelationId = correlationId,
                        Succeeded = true,
                        Code = ExecutionResultCodes.Succeeded,
                        Message = $"{task.Name} started successfully.",
                        ProjectCode = project.ProjectId,
                        TaskId = command.TaskId,
                        PreviousState = execution.State,
                        CurrentState = targetState,
                        PreviousPhase = execution.Phase,
                        CurrentPhase = targetPhase,
                        PreviousVersion = execution.Version,
                        CurrentVersion = newVersion,
                        CurrentProgress = task.Progress,
                        ReadinessScore = 100,
                        Issues = issues
                    };

                    await _repository.InsertOutboxAsync(
                        connection, transaction, eventId, command.CommandId, correlationId,
                        project.ProjectId, command.TaskId, ExecutionEventTypes.TaskStarted,
                        JsonSerializer.Serialize(new
                        {
                            EventId = eventId,
                            command.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = project.ProjectId,
                            command.TaskId,
                            TaskName = task.Name,
                            PreviousState = execution.State.ToString(),
                            CurrentState = targetState.ToString(),
                            Version = newVersion,
                            PerformedByUserId = user.UserId,
                            OccurredAtUtc = occurredAtUtc
                        }, JsonOptions),
                        occurredAtUtc,
                        token);

                    await _repository.CompleteCommandAsync(
                        connection, transaction, command.CommandId,
                        "Completed", result.Code, result.Message,
                        JsonSerializer.Serialize(result, JsonOptions), occurredAtUtc, token);

                    return result;
                },
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Start task command failed. CommandId: {CommandId}, TaskId: {TaskId}",
                command.CommandId, command.TaskId);
            return Failure(command, ExecutionResultCodes.UnexpectedFailure,
                "The task could not be started. No partial update was committed.",
                project.ProjectId, correlationId);
        }
    }

    private async Task<ExecutionCommandResult> RejectAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ExecutionCommandResult result,
        CancellationToken cancellationToken)
    {
        await _repository.CompleteCommandAsync(connection, transaction, result.CommandId,
            "Rejected", result.Code, result.Message,
            JsonSerializer.Serialize(result, JsonOptions), DateTime.UtcNow, cancellationToken);
        return result;
    }

    private static ExecutionCommandResult ResolveExisting(
        StartTaskCommand command,
        Guid correlationId,
        string projectCode,
        TaskProgressCommandJournalRecord existing)
    {
        if (!string.IsNullOrWhiteSpace(existing.ResultJson))
        {
            try
            {
                var result = JsonSerializer.Deserialize<ExecutionCommandResult>(existing.ResultJson, JsonOptions);
                if (result is not null) return result;
            }
            catch (JsonException) { }
        }

        return Failure(command, ExecutionResultCodes.CommandInProgress,
            $"Command {command.CommandId} already exists with status '{existing.CommandStatus}'.",
            projectCode, correlationId);
    }

    private static ExecutionCommandResult Failure(
        StartTaskCommand command,
        string code,
        string message,
        string projectCode = "",
        Guid? correlationId = null,
        TaskExecutionRecord? execution = null,
        IReadOnlyList<ExecutionValidationIssue>? issues = null) => new()
    {
        CommandId = command.CommandId,
        CorrelationId = correlationId ??
            (command.CorrelationId == Guid.Empty ? command.CommandId : command.CorrelationId),
        Succeeded = false,
        Code = code,
        Message = message,
        ProjectCode = projectCode,
        TaskId = command.TaskId,
        PreviousState = execution?.State,
        CurrentState = execution?.State,
        PreviousPhase = execution?.Phase,
        CurrentPhase = execution?.Phase,
        PreviousVersion = execution?.Version,
        CurrentVersion = execution?.Version,
        Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
    };
}
