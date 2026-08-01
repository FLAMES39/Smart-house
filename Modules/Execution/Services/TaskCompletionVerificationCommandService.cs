using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.StateMachine;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskCompletionVerificationCommandService
    : ITaskCompletionVerificationCommandService
{
    private const string TaskRightCode = "taskmanagement";
    private const int MinimumDecisionCommentLength = 5;
    private const int MaximumDecisionCommentLength = 2000;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly ITaskProgressCommandService _progressCommandService;
    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly ITaskProgressRepository _repository;
    private readonly ITaskRollupService _rollupService;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProjectContextService _projectContextService;
    private readonly PermissionHelper _permissionHelper;
    private readonly ILogger<TaskCompletionVerificationCommandService> _logger;

    public TaskCompletionVerificationCommandService(
        ITaskProgressCommandService progressCommandService,
        IDatabaseTransactionRunner transactionRunner,
        ITaskProgressRepository repository,
        ITaskRollupService rollupService,
        IExecutionStateMachine stateMachine,
        ICurrentUserService currentUserService,
        IProjectContextService projectContextService,
        PermissionHelper permissionHelper,
        ILogger<TaskCompletionVerificationCommandService> logger)
    {
        _progressCommandService = progressCommandService
            ?? throw new ArgumentNullException(nameof(progressCommandService));
        _transactionRunner = transactionRunner
            ?? throw new ArgumentNullException(nameof(transactionRunner));
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _rollupService = rollupService
            ?? throw new ArgumentNullException(nameof(rollupService));
        _stateMachine = stateMachine
            ?? throw new ArgumentNullException(nameof(stateMachine));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(nameof(permissionHelper));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ProgressCommandResult> ApproveAsync(
        VerifyTaskCompletionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var normalizedComment = NormalizeComment(
            command.VerificationComment);

        if (normalizedComment.Length < MinimumDecisionCommentLength)
        {
            return Task.FromResult(
                InvalidDecision(
                    command.CommandId,
                    command.CorrelationId,
                    command.TaskId,
                    ExecutionResultCodes.DecisionCommentRequired,
                    $"Provide a verification comment of at least {MinimumDecisionCommentLength} characters."));
        }

        return _progressCommandService.VerifyCompletionAsync(
            command with { VerificationComment = normalizedComment },
            cancellationToken);
    }

    public async Task<ProgressCommandResult> ReturnForReworkAsync(
        ReturnTaskForReworkCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var validation = ValidateReturnCommand(command);
        if (validation is not null)
            return validation;

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        var projectContext =
            await _projectContextService.GetCurrentProjectAsync(
                cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.ProjectRequired,
                "Select the task's specific project before returning it for rework.");
        }

        var canApprove = await _permissionHelper.HasPermissionAsync(
            TaskRightCode,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canApprove)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.AccessDenied,
                "You do not have permission to return task completion for rework.",
                projectContext.ProjectId);
        }

        var correlationId = command.CorrelationId == Guid.Empty
            ? command.CommandId
            : command.CorrelationId;

        try
        {
            return await _transactionRunner.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existing =
                        await _repository.GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            token);

                    if (existing is not null)
                    {
                        return ResolveExistingCommand(
                            command,
                            correlationId,
                            projectContext.ProjectId,
                            existing);
                    }

                    var requestJson = JsonSerializer.Serialize(
                        command,
                        JsonOptions);

                    var inserted = await _repository.TryInsertCommandAsync(
                        connection,
                        transaction,
                        new TaskProgressCommandEnvelope
                        {
                            CommandId = command.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = projectContext.ProjectId,
                            TaskId = command.TaskId,
                            CommandCode =
                                ExecutionCommandCodes.ReturnTaskForRework,
                            ExpectedVersion = command.ExpectedVersion,
                            RequestedByUserId = currentUser.UserId,
                            RequestedAtUtc = DateTime.UtcNow,
                            Source = command.Source,
                            Comment = command.DecisionComment,
                            RequestJson = requestJson
                        },
                        token);

                    if (!inserted)
                    {
                        var concurrent =
                            await _repository.GetCommandForUpdateAsync(
                                connection,
                                transaction,
                                command.CommandId,
                                token);

                        return concurrent is null
                            ? InvalidDecision(
                                command.CommandId,
                                correlationId,
                                command.TaskId,
                                ExecutionResultCodes.CommandInProgress,
                                "The decision command is already being processed.",
                                projectContext.ProjectId)
                            : ResolveExistingCommand(
                                command,
                                correlationId,
                                projectContext.ProjectId,
                                concurrent);
                    }

                    var task = await _repository.GetTaskForUpdateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        command.TaskId,
                        token);

                    if (task is null)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            InvalidDecision(
                                command.CommandId,
                                correlationId,
                                command.TaskId,
                                ExecutionResultCodes.TaskNotFound,
                                "The task was not found in the selected project.",
                                projectContext.ProjectId),
                            token);
                    }

                    var execution =
                        await _repository.GetExecutionStateForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            command.TaskId,
                            token);

                    if (execution is null)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            InvalidDecision(
                                command.CommandId,
                                correlationId,
                                command.TaskId,
                                ExecutionResultCodes.ExecutionStateMissing,
                                "The task execution state is missing.",
                                projectContext.ProjectId),
                            token);
                    }

                    if (execution.Version != command.ExpectedVersion)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            FailureFromCurrentState(
                                command,
                                correlationId,
                                projectContext.ProjectId,
                                ExecutionResultCodes.ConcurrencyConflict,
                                $"The task changed after it was loaded. Expected version {command.ExpectedVersion}, current version {execution.Version}.",
                                task.Progress,
                                execution),
                            token);
                    }

                    if (!_stateMachine.TryReturnForRework(
                            execution.State,
                            out var targetState,
                            out var targetPhase,
                            out var transitionMessage))
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            FailureFromCurrentState(
                                command,
                                correlationId,
                                projectContext.ProjectId,
                                ExecutionResultCodes.InvalidState,
                                transitionMessage ??
                                "The task cannot be returned for rework from its current state.",
                                task.Progress,
                                execution),
                            token);
                    }

                    var submission = await _repository
                        .GetCurrentVerificationSubmissionForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            command.TaskId,
                            execution.Version,
                            token);

                    if (submission is null)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            FailureFromCurrentState(
                                command,
                                correlationId,
                                projectContext.ProjectId,
                                ExecutionResultCodes
                                    .VerificationSubmissionNotFound,
                                "The active completion submission could not be found.",
                                task.Progress,
                                execution),
                            token);
                    }

                    if (submission.PreviousProgress is < 0m or >= 100m)
                    {
                        throw new InvalidOperationException(
                            $"Submission {submission.SubmissionCommandId} contains invalid pre-submission progress {submission.PreviousProgress}.");
                    }

                    var occurredAtUtc = DateTime.UtcNow;
                    var restoredProgress = decimal.Round(
                        submission.PreviousProgress,
                        4,
                        MidpointRounding.AwayFromZero);
                    var newVersion = execution.Version + 1;

                    var taskRows = await _repository.UpdateTaskAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        command.TaskId,
                        restoredProgress,
                        task.Work,
                        task.Notes,
                        "Rework Required",
                        token);

                    if (taskRows != 1)
                    {
                        throw new InvalidOperationException(
                            "The task could not be returned to delivery.");
                    }

                    var stateRows =
                        await _repository.UpdateExecutionStateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            command.TaskId,
                            execution.Version,
                            targetState,
                            targetPhase,
                            "Returned",
                            command.CommandId,
                            ExecutionCommandCodes.ReturnTaskForRework,
                            currentUser.UserId,
                            occurredAtUtc,
                            token);

                    if (stateRows != 1)
                    {
                        throw new InvalidOperationException(
                            "The execution state changed concurrently.");
                    }

                    var eventId = Guid.NewGuid();

                    await _repository.InsertExecutionHistoryAsync(
                        connection,
                        transaction,
                        eventId,
                        command.CommandId,
                        correlationId,
                        projectContext.ProjectId,
                        command.TaskId,
                        ExecutionCommandCodes.ReturnTaskForRework,
                        execution.State,
                        targetState,
                        execution.Phase,
                        targetPhase,
                        task.Progress,
                        restoredProgress,
                        execution.Version,
                        newVersion,
                        currentUser.UserId,
                        occurredAtUtc,
                        command.Source,
                        command.DecisionComment,
                        JsonSerializer.Serialize(
                            new
                            {
                                command.ReasonCode,
                                submission.SubmissionCommandId,
                                submission.SubmittedByUserId,
                                submission.SubmittedAtUtc,
                                RestoredProgress = restoredProgress
                            },
                            JsonOptions),
                        token);

                    var rollup = await _rollupService.RecalculateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        command.TaskId,
                        command.CommandId,
                        correlationId,
                        currentUser.UserId,
                        command.Source,
                        occurredAtUtc,
                        token);

                    await _repository.InsertProgressTimestampAsync(
                        connection,
                        transaction,
                        task,
                        restoredProgress,
                        task.Work,
                        "Rework Required",
                        rollup.Project.CurrentProgress,
                        occurredAtUtc,
                        token);

                    var result = new ProgressCommandResult
                    {
                        CommandId = command.CommandId,
                        CorrelationId = correlationId,
                        Succeeded = true,
                        Code = ExecutionResultCodes.Succeeded,
                        Message =
                            $"{task.Name} was returned for rework.",
                        ProjectCode = projectContext.ProjectId,
                        TaskId = command.TaskId,
                        PreviousState = execution.State,
                        CurrentState = targetState,
                        PreviousPhase = execution.Phase,
                        CurrentPhase = targetPhase,
                        PreviousVersion = execution.Version,
                        CurrentVersion = newVersion,
                        PreviousProgress = task.Progress,
                        CurrentProgress = restoredProgress,
                        ProjectProgress =
                            rollup.Project.CurrentProgress,
                        ParentRollups = rollup.Parents
                    };

                    var payload = JsonSerializer.Serialize(
                        new
                        {
                            EventId = eventId,
                            CommandId = command.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = projectContext.ProjectId,
                            command.TaskId,
                            TaskName = task.Name,
                            SubmissionCommandId =
                                submission.SubmissionCommandId,
                            command.ReasonCode,
                            command.DecisionComment,
                            PreviousProgress = task.Progress,
                            RestoredProgress = restoredProgress,
                            Version = newVersion,
                            ParentRollups = rollup.Parents,
                            ProjectProgress = rollup.Project,
                            ReturnedByUserId = currentUser.UserId,
                            OccurredAtUtc = occurredAtUtc
                        },
                        JsonOptions);

                    await _repository.InsertOutboxEventAsync(
                        connection,
                        transaction,
                        eventId,
                        command.CommandId,
                        correlationId,
                        projectContext.ProjectId,
                        command.TaskId,
                        ExecutionEventTypes.TaskReturnedForRework,
                        payload,
                        occurredAtUtc,
                        token);

                    await _repository.CompleteCommandAsync(
                        connection,
                        transaction,
                        command.CommandId,
                        "Completed",
                        result.Code,
                        result.Message,
                        JsonSerializer.Serialize(result, JsonOptions),
                        occurredAtUtc,
                        token);

                    return result;
                },
                cancellationToken: cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Return-for-rework command failed. CommandId: {CommandId}, TaskId: {TaskId}",
                command.CommandId,
                command.TaskId);

            return InvalidDecision(
                command.CommandId,
                correlationId,
                command.TaskId,
                ExecutionResultCodes.UnexpectedFailure,
                "The task could not be returned for rework. No partial update was committed.",
                projectContext.ProjectId);
        }
    }

    private static ProgressCommandResult? ValidateReturnCommand(
        ReturnTaskForReworkCommand command)
    {
        if (command.CommandId == Guid.Empty)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.InvalidCommand,
                "CommandId is required.");
        }

        if (command.TaskId <= 0 || command.ExpectedVersion <= 0)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.InvalidCommand,
                "A valid task ID and execution version are required.");
        }

        if (!CompletionVerificationReasonCodes.All.Contains(
                command.ReasonCode?.Trim() ?? string.Empty))
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.ReworkReasonRequired,
                "Select a valid return reason.");
        }

        var comment = NormalizeComment(command.DecisionComment);

        if (comment.Length < MinimumDecisionCommentLength)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.DecisionCommentRequired,
                $"Provide a return comment of at least {MinimumDecisionCommentLength} characters.");
        }

        if (comment.Length > MaximumDecisionCommentLength)
        {
            return InvalidDecision(
                command.CommandId,
                command.CorrelationId,
                command.TaskId,
                ExecutionResultCodes.DecisionCommentRequired,
                $"The decision comment cannot exceed {MaximumDecisionCommentLength:N0} characters.");
        }

        return null;
    }

    private async Task<ProgressCommandResult> RejectAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ProgressCommandResult result,
        CancellationToken cancellationToken)
    {
        await _repository.CompleteCommandAsync(
            connection,
            transaction,
            result.CommandId,
            "Rejected",
            result.Code,
            result.Message,
            JsonSerializer.Serialize(result, JsonOptions),
            DateTime.UtcNow,
            cancellationToken);

        return result;
    }

    private static ProgressCommandResult ResolveExistingCommand(
        ReturnTaskForReworkCommand command,
        Guid correlationId,
        string projectCode,
        TaskProgressCommandJournalRecord existing)
    {
        if (!string.IsNullOrWhiteSpace(existing.ResultJson))
        {
            try
            {
                var result =
                    JsonSerializer.Deserialize<ProgressCommandResult>(
                        existing.ResultJson,
                        JsonOptions);

                if (result is not null)
                    return result;
            }
            catch (JsonException)
            {
                // Return the structured in-progress response below.
            }
        }

        return InvalidDecision(
            command.CommandId,
            correlationId,
            command.TaskId,
            ExecutionResultCodes.CommandInProgress,
            $"Command {command.CommandId} already exists with status '{existing.CommandStatus}'.",
            projectCode);
    }

    private static ProgressCommandResult FailureFromCurrentState(
        ReturnTaskForReworkCommand command,
        Guid correlationId,
        string projectCode,
        string code,
        string message,
        decimal progress,
        TaskExecutionRecord execution)
    {
        return new ProgressCommandResult
        {
            CommandId = command.CommandId,
            CorrelationId = correlationId,
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = projectCode,
            TaskId = command.TaskId,
            PreviousState = execution.State,
            CurrentState = execution.State,
            PreviousPhase = execution.Phase,
            CurrentPhase = execution.Phase,
            PreviousVersion = execution.Version,
            CurrentVersion = execution.Version,
            PreviousProgress = progress,
            CurrentProgress = progress
        };
    }

    private static ProgressCommandResult InvalidDecision(
        Guid commandId,
        Guid correlationId,
        int taskId,
        string code,
        string message,
        string projectCode = "")
    {
        var effectiveCommandId = commandId == Guid.Empty
            ? Guid.NewGuid()
            : commandId;

        return new ProgressCommandResult
        {
            CommandId = effectiveCommandId,
            CorrelationId = correlationId == Guid.Empty
                ? effectiveCommandId
                : correlationId,
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = projectCode,
            TaskId = taskId
        };
    }

    private static string NormalizeComment(string? value)
    {
        var normalized = value?.Trim() ?? string.Empty;

        return normalized.Length <= MaximumDecisionCommentLength
            ? normalized
            : normalized[..MaximumDecisionCommentLength];
    }
}
