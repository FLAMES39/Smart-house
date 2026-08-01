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

public sealed class TaskProgressCommandService : ITaskProgressCommandService
{
    private const string TaskRightCode = "taskmanagement";

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly ITaskProgressRepository _repository;
    private readonly ITaskRollupService _rollupService;
    private readonly ITaskProgressPolicy _policy;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly ITaskCompletionWorkflowRepository _completionWorkflowRepository;
    private readonly ITaskCompletionWorkflowCoordinator _completionWorkflowCoordinator;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProjectContextService _projectContextService;
    private readonly PermissionHelper _permissionHelper;
    private readonly ILogger<TaskProgressCommandService> _logger;

    public TaskProgressCommandService(
        IDatabaseTransactionRunner transactionRunner,
        ITaskProgressRepository repository,
        ITaskRollupService rollupService,
        ITaskProgressPolicy policy,
        IExecutionStateMachine stateMachine,
        ITaskCompletionWorkflowRepository
            completionWorkflowRepository,
        ITaskCompletionWorkflowCoordinator
            completionWorkflowCoordinator,
        ICurrentUserService currentUserService,
        IProjectContextService projectContextService,
        PermissionHelper permissionHelper,
        ILogger<TaskProgressCommandService> logger)
    {
        _transactionRunner = transactionRunner
            ?? throw new ArgumentNullException(nameof(transactionRunner));
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _rollupService = rollupService
            ?? throw new ArgumentNullException(nameof(rollupService));
        _policy = policy
            ?? throw new ArgumentNullException(nameof(policy));
        _stateMachine = stateMachine
            ?? throw new ArgumentNullException(nameof(stateMachine));
        _completionWorkflowRepository =
            completionWorkflowRepository
            ?? throw new ArgumentNullException(
                nameof(completionWorkflowRepository));
        _completionWorkflowCoordinator =
            completionWorkflowCoordinator
            ?? throw new ArgumentNullException(
                nameof(completionWorkflowCoordinator));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(nameof(permissionHelper));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ProgressCommandResult> RecordProgressAsync(
        RecordTaskProgressCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(
            new ProgressRequest
            {
                Operation = TaskProgressOperation.RecordProgress,
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                TaskId = command.TaskId,
                ExpectedVersion = command.ExpectedVersion,
                ProposedProgress = command.NewProgress,
                ProposedWork = command.Work,
                Notes = command.Notes,
                Comment = command.Comment,
                Source = command.Source,
                CommandCode = ExecutionCommandCodes.RecordTaskProgress,
                EventType = ExecutionEventTypes.TaskProgressRecorded,
                RequiredRight = UserAccessRight.Edit,
                RequestJson = JsonSerializer.Serialize(command, JsonOptions)
            },
            cancellationToken);
    }

    public Task<ProgressCommandResult> SubmitForVerificationAsync(SubmitTaskForVerificationCommand command,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(
            new ProgressRequest
            {
                Operation = TaskProgressOperation.SubmitForVerification,
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                TaskId = command.TaskId,
                ExpectedVersion = command.ExpectedVersion,
                ProposedProgress = 100m,
                ProposedWork = command.Work,
                Notes = command.Notes,
                Comment = command.Comment,
                Source = command.Source,
                CommandCode =
                    ExecutionCommandCodes.SubmitTaskForVerification,
                EventType =
                    ExecutionEventTypes.TaskSubmittedForVerification,
                RequiredRight = UserAccessRight.Edit,
                RequestJson = JsonSerializer.Serialize(command, JsonOptions)
            },
            cancellationToken);
    }

    public Task<ProgressCommandResult> VerifyCompletionAsync(
        VerifyTaskCompletionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var correlationId = command.CorrelationId == Guid.Empty
            ? command.CommandId
            : command.CorrelationId;

        return Task.FromResult(
            new ProgressCommandResult
            {
                CommandId = command.CommandId,
                CorrelationId = correlationId,
                Succeeded = false,
                Code = ExecutionResultCodes.AccessDenied,
                Message =
                    "Task completion can only be finalized by the " +
                    "last configured completion-workflow approver.",
                TaskId = command.TaskId,
                PreviousVersion = command.ExpectedVersion,
                CurrentVersion = command.ExpectedVersion
            });
    }

    private async Task<ProgressCommandResult> ExecuteAsync(ProgressRequest request,CancellationToken cancellationToken)
    {
        var invalid = ValidateRequest(request);
        if (invalid is not null)
            return invalid;

        var currentUser =
            await _currentUserService.GetCurrentUserAsync(
                cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return Failure(
                request,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        var projectContext =
            await _projectContextService.GetCurrentProjectAsync(
                cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
        {
            return Failure(
                request,
                ExecutionResultCodes.ProjectRequired,
                "Select a specific project before performing an execution command.");
        }

        var hasRight = await _permissionHelper.HasPermissionAsync(
            TaskRightCode,
            request.RequiredRight,
            cancellationToken);

        if (!hasRight)
        {
            return Failure(
                request,
                ExecutionResultCodes.AccessDenied,
                request.RequiredRight == UserAccessRight.Approve
                    ? "You do not have permission to verify task completion."
                    : "You do not have permission to update task progress.",
                projectContext.ProjectId);
        }

        TaskCompletionWorkflowRoute? completionRoute = null;

        if (request.Operation ==
            TaskProgressOperation.SubmitForVerification)
        {
            try
            {
                completionRoute = await _completionWorkflowCoordinator
                    .ResolveRouteAsync(
                        currentUser.UserId,
                        cancellationToken);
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
                    "Task-completion workflow resolution failed. " +
                    "TaskId: {TaskId}, UserId: {UserId}",
                    request.TaskId,
                    currentUser.UserId);

                return Failure(
                    request,
                    ExecutionResultCodes.UnexpectedFailure,
                    "The task-completion workflow could not be resolved.",
                    projectContext.ProjectId);
            }

            if (!completionRoute.Succeeded)
            {
                return Failure(
                    request,
                    completionRoute.Code,
                    completionRoute.Message,
                    projectContext.ProjectId);
            }
        }

        var correlationId = request.CorrelationId == Guid.Empty
            ? request.CommandId
            : request.CorrelationId;

        try
        {
            return await _transactionRunner.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existing =
                        await _repository.GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            request.CommandId,
                            token);

                    if (existing is not null)
                    {
                        return ResolveExisting(
                            request,
                            correlationId,
                            projectContext.ProjectId,
                            existing);
                    }

                    var requestedAtUtc = DateTime.UtcNow;

                    var inserted = await _repository.TryInsertCommandAsync(
                        connection,
                        transaction,
                        new TaskProgressCommandEnvelope
                        {
                            CommandId = request.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = projectContext.ProjectId,
                            TaskId = request.TaskId,
                            CommandCode = request.CommandCode,
                            ExpectedVersion = request.ExpectedVersion,
                            RequestedByUserId = currentUser.UserId,
                            RequestedAtUtc = requestedAtUtc,
                            Source = request.Source,
                            Comment = request.Comment,
                            RequestJson = request.RequestJson
                        },
                        token);

                    if (!inserted)
                    {
                        var concurrent =
                            await _repository.GetCommandForUpdateAsync(
                                connection,
                                transaction,
                                request.CommandId,
                                token);

                        return concurrent is null
                            ? Failure(
                                request,
                                ExecutionResultCodes.CommandInProgress,
                                "The command is already being processed.",
                                projectContext.ProjectId,
                                correlationId)
                            : ResolveExisting(
                                request,
                                correlationId,
                                projectContext.ProjectId,
                                concurrent);
                    }

                    var task = await _repository.GetTaskForUpdateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        token);

                    if (task is null)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                ExecutionResultCodes.TaskNotFound,
                                "The selected task was not found in the current project.",
                                projectContext.ProjectId,
                                correlationId),
                            token);
                    }

                    var execution =
                        await _repository.GetExecutionStateForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            request.TaskId,
                            token);

                    if (execution is null)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                ExecutionResultCodes.ExecutionStateMissing,
                                "The task does not have an execution-state record.",
                                projectContext.ProjectId,
                                correlationId),
                            token);
                    }

                    if (execution.Version != request.ExpectedVersion)
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                ExecutionResultCodes.ConcurrencyConflict,
                                $"The task changed after it was loaded. Expected version {request.ExpectedVersion}, current version {execution.Version}.",
                                projectContext.ProjectId,
                                correlationId,
                                task.Progress,
                                execution),
                            token);
                    }

                    if (!TryResolveTransition(
                            request.Operation,
                            execution.State,
                            out var targetState,
                            out var targetPhase,
                            out var transitionMessage))
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                ExecutionResultCodes.InvalidState,
                                transitionMessage ??
                                "The execution-state transition is invalid.",
                                projectContext.ProjectId,
                                correlationId,
                                task.Progress,
                                execution),
                            token);
                    }

                    var isParent =
                        await _repository.HasChildTasksAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            request.TaskId,
                            token);

                    var assignments =
                        await _repository.GetAssignmentsForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            request.TaskId,
                            token);

                    var dependencyDefinition =
                        TaskDependencyParser.Parse(task.Predecessor);

                    var dependencyIds = dependencyDefinition.Dependencies
                        .Select(item => item.TaskId)
                        .Distinct()
                        .ToArray();

                    var predecessors =
                        await _repository.GetPredecessorsForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            dependencyIds,
                            token);

                    var proposedProgress =
                        request.Operation ==
                        TaskProgressOperation.VerifyCompletion
                            ? task.Progress
                            : request.ProposedProgress;

                    var proposedWork =
                        request.Operation ==
                        TaskProgressOperation.VerifyCompletion
                            ? task.Work
                            : request.ProposedWork;

                    var proposedNotes =
                        request.Operation ==
                        TaskProgressOperation.VerifyCompletion
                            ? task.Notes
                            : request.Notes;

                    var policy = _policy.Evaluate(
                        request.Operation,
                        task,
                        execution,
                        isParent,
                        proposedProgress,
                        proposedWork,
                        proposedNotes,
                        assignments,
                        dependencyDefinition,
                        predecessors);

                    if (!policy.IsAllowed)
                    {
                        var code =
                            request.Operation ==
                            TaskProgressOperation.VerifyCompletion
                                ? ExecutionResultCodes.VerificationPolicyFailed
                                : ExecutionResultCodes.ProgressPolicyFailed;

                        var policyFailure = Failure(
                            request,
                            code,
                            request.Operation ==
                            TaskProgressOperation.VerifyCompletion
                                ? "The task did not satisfy completion-verification rules."
                                : "The progress update did not satisfy execution policy.",
                            projectContext.ProjectId,
                            correlationId,
                            task.Progress,
                            execution,
                            policy.Issues);

                        return await RejectAsync(
                            connection,
                            transaction,
                            policyFailure,
                            token);
                    }

                    if (request.Operation ==
                            TaskProgressOperation.SubmitForVerification &&
                        await _completionWorkflowRepository
                            .HasPendingRequestForTaskAsync(
                                connection,
                                transaction,
                                projectContext.ProjectId,
                                request.TaskId,
                                token))
                    {
                        return await RejectAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                TaskCompletionWorkflowCodes
                                    .RequestAlreadyPending,
                                "The task already has a pending " +
                                "completion approval request.",
                                projectContext.ProjectId,
                                correlationId,
                                task.Progress,
                                execution),
                            token);
                    }

                    var occurredAtUtc = DateTime.UtcNow;
                    var newVersion = execution.Version + 1;
                    var legacyStatus =
                        ResolveLegacyStatus(request.Operation);
                    var verificationStatus =
                        ResolveVerificationStatus(request.Operation);

                    var taskRows = await _repository.UpdateTaskAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        policy.NormalizedProgress,
                        policy.NormalizedWork,
                        policy.NormalizedNotes,
                        legacyStatus,
                        token);

                    if (taskRows != 1)
                    {
                        throw new InvalidOperationException(
                            "The task progress record could not be updated.");
                    }

                    var stateRows =
                        await _repository.UpdateExecutionStateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            request.TaskId,
                            execution.Version,
                            targetState,
                            targetPhase,
                            verificationStatus,
                            request.CommandId,
                            request.CommandCode,
                            currentUser.UserId,
                            occurredAtUtc,
                            token);

                    if (stateRows != 1)
                    {
                        throw new InvalidOperationException(
                            "The execution state changed concurrently.");
                    }

                    TaskCompletionWorkflowRuntime?
                        completionWorkflow = null;

                    if (request.Operation ==
                        TaskProgressOperation.SubmitForVerification)
                    {
                        completionWorkflow =
                            await _completionWorkflowCoordinator
                                .CreateRequestAsync(
                                    connection,
                                    transaction,
                                    completionRoute!,
                                    projectContext.ProjectId,
                                    request.TaskId,
                                    request.CommandId,
                                    newVersion,
                                    task.Progress,
                                    policy.NormalizedWork,
                                    request.Comment,
                                    currentUser.UserId,
                                    currentUser.AppCode,
                                    occurredAtUtc,
                                    token);
                    }

                    var eventId = Guid.NewGuid();

                    await _repository.InsertExecutionHistoryAsync(
                        connection,
                        transaction,
                        eventId,
                        request.CommandId,
                        correlationId,
                        projectContext.ProjectId,
                        request.TaskId,
                        request.CommandCode,
                        execution.State,
                        targetState,
                        execution.Phase,
                        targetPhase,
                        task.Progress,
                        policy.NormalizedProgress,
                        execution.Version,
                        newVersion,
                        currentUser.UserId,
                        occurredAtUtc,
                        request.Source,
                        request.Comment,
                        JsonSerializer.Serialize(
                            new
                            {
                                policy.NormalizedWork,
                                CompletionRequestNo =
                                    completionWorkflow?.RequestNo,
                                CompletionWorkflowCode =
                                    completionWorkflow?.WorkflowCode,
                                CompletionCurrentRoleCode =
                                    completionWorkflow?.CurrentRoleCode,
                                CompletionApprovalLevel =
                                    completionWorkflow?.ApprovalLevel,
                                PolicyIssues = policy.Issues
                                    .Where(issue => !issue.IsBlocking)
                            },
                            JsonOptions),
                        token);

                    var rollup = await _rollupService.RecalculateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        request.CommandId,
                        correlationId,
                        currentUser.UserId,
                        request.Source,
                        occurredAtUtc,
                        token);

                    await _repository.InsertProgressTimestampAsync(
                        connection,
                        transaction,
                        task,
                        policy.NormalizedProgress,
                        policy.NormalizedWork,
                        legacyStatus,
                        rollup.Project.CurrentProgress,
                        occurredAtUtc,
                        token);

                    var result = new ProgressCommandResult
                    {
                        CommandId = request.CommandId,
                        CorrelationId = correlationId,
                        Succeeded = true,
                        Code = ExecutionResultCodes.Succeeded,
                        Message = ResolveSuccessMessage(
                            request.Operation,
                            task.Name,
                            policy.NormalizedProgress),
                        ProjectCode = projectContext.ProjectId,
                        TaskId = request.TaskId,
                        PreviousState = execution.State,
                        CurrentState = targetState,
                        PreviousPhase = execution.Phase,
                        CurrentPhase = targetPhase,
                        PreviousVersion = execution.Version,
                        CurrentVersion = newVersion,
                        PreviousProgress = task.Progress,
                        CurrentProgress = policy.NormalizedProgress,
                        ProjectProgress =
                            rollup.Project.CurrentProgress,
                        ParentRollups = rollup.Parents,
                        Issues = policy.Issues
                    };

                    var payload = JsonSerializer.Serialize(
                        new
                        {
                            EventId = eventId,
                            CommandId = request.CommandId,
                            CorrelationId = correlationId,
                            ProjectCode = projectContext.ProjectId,
                            request.TaskId,
                            TaskName = task.Name,
                            CommandCode = request.CommandCode,
                            PreviousState = execution.State.ToString(),
                            CurrentState = targetState.ToString(),
                            PreviousProgress = task.Progress,
                            CurrentProgress = policy.NormalizedProgress,
                            Version = newVersion,
                            ParentRollups = rollup.Parents,
                            ProjectProgress = rollup.Project,
                            RequestNo =
                                completionWorkflow?.RequestNo,
                            WorkflowCode =
                                completionWorkflow?.WorkflowCode,
                            CurrentRoleCode =
                                completionWorkflow?.CurrentRoleCode,
                            ApprovalLevel =
                                completionWorkflow?.ApprovalLevel,
                            RequestedByUserId =
                                completionWorkflow?.RequestedByUserId,
                            PerformedByUserId = currentUser.UserId,
                            OccurredAtUtc = occurredAtUtc
                        },
                        JsonOptions);

                    await _repository.InsertOutboxEventAsync(
                        connection,
                        transaction,
                        eventId,
                        request.CommandId,
                        correlationId,
                        projectContext.ProjectId,
                        request.TaskId,
                        request.EventType,
                        payload,
                        occurredAtUtc,
                        token);

                    await _repository.CompleteCommandAsync(
                        connection,
                        transaction,
                        request.CommandId,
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
                "Task progress command failed. CommandId: {CommandId}, CommandCode: {CommandCode}, TaskId: {TaskId}",
                request.CommandId,
                request.CommandCode,
                request.TaskId);

            return Failure(
                request,
                ExecutionResultCodes.UnexpectedFailure,
                "The execution command failed unexpectedly. No partial task update was committed.",
                projectContext.ProjectId,
                correlationId);
        }
    }

    private bool TryResolveTransition(
        TaskProgressOperation operation,
        TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? message)
    {
        return operation switch
        {
            TaskProgressOperation.RecordProgress =>
                _stateMachine.TryRecordProgress(
                    currentState,
                    out targetState,
                    out targetPhase,
                    out message),

            TaskProgressOperation.SubmitForVerification =>
                _stateMachine.TrySubmitForVerification(
                    currentState,
                    out targetState,
                    out targetPhase,
                    out message),

            TaskProgressOperation.VerifyCompletion =>
                _stateMachine.TryVerifyCompletion(
                    currentState,
                    out targetState,
                    out targetPhase,
                    out message),

            _ => ThrowUnknownOperation(
                operation,
                out targetState,
                out targetPhase,
                out message)
        };
    }

    private static bool ThrowUnknownOperation(
        TaskProgressOperation operation,
        out TaskExecutionState state,
        out TaskExecutionPhase phase,
        out string? message)
    {
        state = default;
        phase = default;
        message = $"Unsupported progress operation '{operation}'.";
        return false;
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

    private static ProgressCommandResult ResolveExisting(
        ProgressRequest request,
        Guid correlationId,
        string projectCode,
        TaskProgressCommandJournalRecord existing)
    {
        if (!string.IsNullOrWhiteSpace(existing.ResultJson))
        {
            try
            {
                var parsed =
                    JsonSerializer.Deserialize<ProgressCommandResult>(
                        existing.ResultJson,
                        JsonOptions);

                if (parsed is not null)
                    return parsed;
            }
            catch (JsonException)
            {
                // Return a structured in-progress response below.
            }
        }

        return Failure(
            request,
            ExecutionResultCodes.CommandInProgress,
            $"Command {request.CommandId} already exists with status '{existing.CommandStatus}'.",
            projectCode,
            correlationId);
    }

    private static ProgressCommandResult? ValidateRequest(
        ProgressRequest request)
    {
        if (request.CommandId == Guid.Empty)
        {
            return Failure(
                request,
                ExecutionResultCodes.InvalidCommand,
                "CommandId is required.");
        }

        if (request.TaskId <= 0)
        {
            return Failure(
                request,
                ExecutionResultCodes.InvalidCommand,
                "A valid task ID is required.");
        }

        if (request.ExpectedVersion <= 0)
        {
            return Failure(
                request,
                ExecutionResultCodes.InvalidCommand,
                "A valid execution-state version is required.");
        }

        if (string.IsNullOrWhiteSpace(request.CommandCode) ||
            string.IsNullOrWhiteSpace(request.EventType))
        {
            return Failure(
                request,
                ExecutionResultCodes.InvalidCommand,
                "The execution command type is incomplete.");
        }

        return null;
    }

    private static ProgressCommandResult Failure(
        ProgressRequest request,
        string code,
        string message,
        string projectCode = "",
        Guid? correlationId = null,
        decimal? currentProgress = null,
        TaskExecutionRecord? execution = null,
        IReadOnlyList<ExecutionValidationIssue>? issues = null)
    {
        return new ProgressCommandResult
        {
            CommandId = request.CommandId,
            CorrelationId = correlationId ??
                (request.CorrelationId == Guid.Empty
                    ? request.CommandId
                    : request.CorrelationId),
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = projectCode,
            TaskId = request.TaskId,
            PreviousState = execution?.State,
            CurrentState = execution?.State,
            PreviousPhase = execution?.Phase,
            CurrentPhase = execution?.Phase,
            PreviousVersion = execution?.Version,
            CurrentVersion = execution?.Version,
            PreviousProgress = currentProgress,
            CurrentProgress = currentProgress,
            Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
        };
    }

    private static string ResolveLegacyStatus(
        TaskProgressOperation operation) => operation switch
        {
            TaskProgressOperation.RecordProgress =>
                "In Progress",

            TaskProgressOperation.SubmitForVerification =>
                "Awaiting Verification",

            TaskProgressOperation.VerifyCompletion =>
                "Completed",

            _ =>
                throw new ArgumentOutOfRangeException(nameof(operation))
        };

    private static string? ResolveVerificationStatus(
        TaskProgressOperation operation) => operation switch
        {
            TaskProgressOperation.RecordProgress => null,
            TaskProgressOperation.SubmitForVerification => "Pending",
            TaskProgressOperation.VerifyCompletion => "Verified",
            _ => null
        };

    private static string ResolveSuccessMessage(
        TaskProgressOperation operation,
        string taskName,
        decimal progress) => operation switch
        {
            TaskProgressOperation.RecordProgress =>
                $"{taskName} progress was recorded at {progress:0.####}%.",

            TaskProgressOperation.SubmitForVerification =>
                $"{taskName} was submitted for completion verification.",

            TaskProgressOperation.VerifyCompletion =>
                $"{taskName} completion was verified successfully.",

            _ =>
                "The execution command completed successfully."
        };

    private sealed record ProgressRequest
    {
        public TaskProgressOperation Operation { get; init; }
        public Guid CommandId { get; init; }
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public decimal ProposedProgress { get; init; }
        public decimal ProposedWork { get; init; }
        public string Notes { get; init; } = string.Empty;
        public string Comment { get; init; } = string.Empty;
        public string Source { get; init; } = string.Empty;
        public string CommandCode { get; init; } = string.Empty;
        public string EventType { get; init; } = string.Empty;
        public UserAccessRight RequiredRight { get; init; }
        public string RequestJson { get; init; } = string.Empty;
    }
}
