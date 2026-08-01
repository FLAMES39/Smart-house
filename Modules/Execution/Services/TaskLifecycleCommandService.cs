using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Policies;
using SmartHouse.Modules.Execution.StateMachine;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Data;
using System.Text.Json;
using LifecycleDependencyParser = SmartHouse.Modules.Execution.Policies.LifecycleDependencyParser;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskLifecycleCommandService : ITaskLifecycleCommandService
{
    private const string TaskRightCode = "taskmanagement";
    private const int MinimumCommentLength = 5;
    private const int MaximumCommentLength = 2000;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private static readonly IReadOnlySet<string> AllowedSeverities =
        new HashSet<string>(
            ["Low", "Medium", "High", "Critical"],
            StringComparer.OrdinalIgnoreCase);

    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly ITaskLifecycleRepository _repository;
    private readonly ITaskProgressRepository _progressRepository;
    private readonly ITaskRollupService _rollupService;
    private readonly ITaskResumePolicy _resumePolicy;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly ITaskCompletionWorkflowRepository
        _completionWorkflowRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProjectContextService _projectContextService;
    private readonly PermissionHelper _permissionHelper;
    private readonly ILogger<TaskLifecycleCommandService> _logger;

    public TaskLifecycleCommandService(
        IDatabaseTransactionRunner transactionRunner,
        ITaskLifecycleRepository repository,
        ITaskProgressRepository progressRepository,
        ITaskRollupService rollupService,
        ITaskResumePolicy resumePolicy,
        IExecutionStateMachine stateMachine,
        ITaskCompletionWorkflowRepository
            completionWorkflowRepository,
        ICurrentUserService currentUserService,
        IProjectContextService projectContextService,
        PermissionHelper permissionHelper,
        ILogger<TaskLifecycleCommandService> logger)
    {
        _transactionRunner = transactionRunner
            ?? throw new ArgumentNullException(nameof(transactionRunner));
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _progressRepository = progressRepository
            ?? throw new ArgumentNullException(nameof(progressRepository));
        _rollupService = rollupService
            ?? throw new ArgumentNullException(nameof(rollupService));
        _resumePolicy = resumePolicy
            ?? throw new ArgumentNullException(nameof(resumePolicy));
        _stateMachine = stateMachine
            ?? throw new ArgumentNullException(nameof(stateMachine));
        _completionWorkflowRepository =
            completionWorkflowRepository
            ?? throw new ArgumentNullException(
                nameof(completionWorkflowRepository));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(nameof(permissionHelper));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<TaskLifecycleCommandResult> PauseAsync(
        PauseTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.PauseTask,
            EventType = ExecutionEventTypes.TaskPaused,
            RequiredRight = UserAccessRight.Edit,
            ReasonCode = command.ReasonCode,
            Comment = command.Comment,
            ExpectedResolutionAtUtc = NormalizeUtc(
                command.ExpectedResumeAtUtc),
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    public Task<TaskLifecycleCommandResult> ResumeAsync(
        ResumeTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.ResumeTask,
            EventType = ExecutionEventTypes.TaskResumed,
            RequiredRight = UserAccessRight.Edit,
            Comment = command.Comment,
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    public Task<TaskLifecycleCommandResult> BlockAsync(
        BlockTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.BlockTask,
            EventType = ExecutionEventTypes.TaskBlocked,
            RequiredRight = UserAccessRight.Edit,
            ReasonCode = command.ReasonCode,
            Comment = command.Description,
            Severity = command.Severity,
            OwnerUserId = command.OwnerUserId,
            ExpectedResolutionAtUtc = NormalizeUtc(
                command.ExpectedResolutionAtUtc),
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    public Task<TaskLifecycleCommandResult> UnblockAsync(
        UnblockTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.UnblockTask,
            EventType = ExecutionEventTypes.TaskUnblocked,
            RequiredRight = UserAccessRight.Edit,
            Comment = command.ResolutionComment,
            EvidenceReference = command.EvidenceReference,
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    public Task<TaskLifecycleCommandResult> CancelAsync(
        CancelTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.CancelTask,
            EventType = ExecutionEventTypes.TaskCancelled,
            RequiredRight = UserAccessRight.Approve,
            ReasonCode = command.ReasonCode,
            Comment = command.Justification,
            ImpactStatement = command.ImpactStatement,
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    public Task<TaskLifecycleCommandResult> RestoreCancelledAsync(
        RestoreCancelledTaskCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(new LifecycleRequest
        {
            CommandId = command.CommandId,
            CorrelationId = command.CorrelationId,
            TaskId = command.TaskId,
            ExpectedVersion = command.ExpectedVersion,
            CommandCode = ExecutionCommandCodes.RestoreCancelledTask,
            EventType = ExecutionEventTypes.CancelledTaskRestored,
            RequiredRight = UserAccessRight.Approve,
            Comment = command.Justification,
            TargetProgress = command.TargetProgress,
            Source = command.Source,
            RequestJson = JsonSerializer.Serialize(command, JsonOptions)
        }, cancellationToken);
    }

    private async Task<TaskLifecycleCommandResult> ExecuteAsync(
        LifecycleRequest request,
        CancellationToken cancellationToken)
    {
        var invalid = ValidateRequest(request);
        if (invalid is not null)
            return invalid;

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return Failure(request,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        var projectContext = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
        {
            return Failure(request,
                ExecutionResultCodes.ProjectRequired,
                "Select a specific project before applying a task lifecycle command.");
        }

        var canApply = await _permissionHelper.HasPermissionAsync(
            TaskRightCode,
            request.RequiredRight,
            cancellationToken);

        if (!canApply)
        {
            return Failure(request,
                ExecutionResultCodes.AccessDenied,
                "You do not have permission to apply this task lifecycle command.",
                projectContext.ProjectId);
        }

        var correlationId = request.CorrelationId == Guid.Empty
            ? request.CommandId
            : request.CorrelationId;

        try
        {
            return await _transactionRunner.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existing = await _repository.GetCommandForUpdateAsync(
                        connection,
                        transaction,
                        request.CommandId,
                        token);

                    if (existing is not null)
                    {
                        return ResolveExisting(request,
                            correlationId,
                            projectContext.ProjectId,
                            existing);
                    }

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
                            RequestedAtUtc = DateTime.UtcNow,
                            Source = request.Source,
                            Comment = request.Comment,
                            RequestJson = request.RequestJson
                        },
                        token);

                    if (!inserted)
                    {
                        var duplicate = await _repository.GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            request.CommandId,
                            token);

                        return duplicate is null
                            ? Failure(request,
                                ExecutionResultCodes.CommandInProgress,
                                "The command is already being processed.",
                                projectContext.ProjectId,
                                correlationId)
                            : ResolveExisting(request,
                                correlationId,
                                projectContext.ProjectId,
                                duplicate);
                    }

                    var task = await _repository.GetTaskForUpdateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        token);

                    if (task is null)
                    {
                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                ExecutionResultCodes.TaskNotFound,
                                "The task was not found in the current project.",
                                projectContext.ProjectId,
                                correlationId),
                            token);
                    }

                    if (await _repository.HasChildrenAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            request.TaskId,
                            token))
                    {
                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                ExecutionResultCodes.ParentTaskProtected,
                                "Roll-up tasks cannot receive direct lifecycle commands.",
                                projectContext.ProjectId,
                                correlationId),
                            token);
                    }

                    var execution = await _repository.GetExecutionForUpdateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        token);

                    if (execution is null)
                    {
                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                ExecutionResultCodes.ExecutionStateMissing,
                                "The task execution state is missing.",
                                projectContext.ProjectId,
                                correlationId,
                                task),
                            token);
                    }

                    if (execution.Version != request.ExpectedVersion)
                    {
                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                ExecutionResultCodes.ConcurrencyConflict,
                                $"The task changed after it was loaded. Expected version {request.ExpectedVersion}, current version {execution.Version}.",
                                projectContext.ProjectId,
                                correlationId,
                                task,
                                execution),
                            token);
                    }

                    TaskCompletionWorkflowRuntime?
                        completionWorkflowToSupersede = null;

                    if (request.CommandCode ==
                            ExecutionCommandCodes.CancelTask &&
                        execution.State ==
                            TaskExecutionState.Verifying)
                    {
                        completionWorkflowToSupersede =
                            await _completionWorkflowRepository
                                .GetPendingRequestForTaskForUpdateAsync(
                                    connection,
                                    transaction,
                                    projectContext.ProjectId,
                                    request.TaskId,
                                    token);

                        if (completionWorkflowToSupersede is null)
                        {
                            return await RejectAsync(
                                connection,
                                transaction,
                                Failure(
                                    request,
                                    TaskCompletionWorkflowCodes
                                        .RequestNotFound,
                                    "A verifying task cannot be " +
                                    "cancelled because its completion " +
                                    "approval request is missing.",
                                    projectContext.ProjectId,
                                    correlationId,
                                    task,
                                    execution),
                                token);
                        }
                    }

                    var transition = ResolveTransition(request,
                        execution,
                        task.Progress);

                    if (!transition.Allowed)
                    {
                        var code = request.CommandCode == ExecutionCommandCodes.UnblockTask &&
                                   execution.PreviousOperationalState is null
                            ? ExecutionResultCodes.PreviousStateMissing
                            : ExecutionResultCodes.InvalidState;

                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                code,
                                transition.Message,
                                projectContext.ProjectId,
                                correlationId,
                                task,
                                execution),
                            token);
                    }

                    var policyIssues = await EvaluateOperationalPolicyAsync(
                        request,
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        task,
                        transition.TargetState,
                        token);

                    if (policyIssues.Count > 0)
                    {
                        var code = policyIssues.Any(issue =>
                                issue.Code.Contains("DEPENDENCY",
                                    StringComparison.OrdinalIgnoreCase))
                            ? ExecutionResultCodes.DependencyBlocked
                            : ExecutionResultCodes.ActiveAssignmentRequired;

                        return await RejectAsync(connection,
                            transaction,
                            Failure(request,
                                code,
                                "The task does not satisfy the operational policy for this command.",
                                projectContext.ProjectId,
                                correlationId,
                                task,
                                execution,
                                policyIssues),
                            token);
                    }

                    var occurredAtUtc = DateTime.UtcNow;
                    var newProgress = request.CommandCode ==
                                      ExecutionCommandCodes.RestoreCancelledTask
                        ? decimal.Round(request.TargetProgress!.Value,
                            4,
                            MidpointRounding.AwayFromZero)
                        : task.Progress;

                    var legacyStatus = ResolveLegacyStatus(
                        request.CommandCode,
                        transition.TargetState);

                    var taskRows = await _repository.UpdateLegacyTaskAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        legacyStatus,
                        request.CommandCode ==
                        ExecutionCommandCodes.RestoreCancelledTask
                            ? newProgress
                            : null,
                        token);

                    if (taskRows != 1)
                    {
                        throw new InvalidOperationException(
                            "The task record could not be updated.");
                    }

                    var metadata = BuildMetadata(request,
                        execution,
                        transition.TargetState,
                        newProgress);

                    var stateRows = await _repository.UpdateLifecycleStateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        request.TaskId,
                        execution.Version,
                        transition.TargetState,
                        transition.TargetPhase,
                        ResolvePreviousOperationalState(request.CommandCode,
                            execution),
                        ResolveReasonCode(request),
                        NormalizeOptional(request.Comment),
                        request.OwnerUserId,
                        request.ExpectedResolutionAtUtc,
                        ResolveVerificationStatus(request.CommandCode),
                        request.CommandCode == ExecutionCommandCodes.BlockTask
                            ? request.ReasonCode
                            : null,
                        request.CommandCode == ExecutionCommandCodes.BlockTask
                            ? request.Comment
                            : null,
                        ResolvePausedAtUtc(
                            request.CommandCode,
                            execution,
                            transition.TargetState,
                            occurredAtUtc),
                        request.CommandCode == ExecutionCommandCodes.BlockTask
                            ? occurredAtUtc
                            : null,
                        request.CommandCode == ExecutionCommandCodes.CancelTask
                            ? occurredAtUtc
                            : null,
                        request.CommandCode ==
                        ExecutionCommandCodes.RestoreCancelledTask
                            ? occurredAtUtc
                            : null,
                        metadata,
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

                    var newVersion = execution.Version + 1;

                    if (completionWorkflowToSupersede is not null)
                    {
                        await SupersedeCompletionWorkflowAsync(
                            connection,
                            transaction,
                            completionWorkflowToSupersede,
                            request,
                            task.Name,
                            correlationId,
                            newVersion,
                            currentUser.UserId,
                            currentUser.AppCode,
                            occurredAtUtc,
                            token);
                    }

                    decimal? projectProgress = null;

                    if (request.CommandCode ==
                        ExecutionCommandCodes.RestoreCancelledTask)
                    {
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

                        projectProgress = rollup.Project.CurrentProgress;

                        var progressTask = await _progressRepository
                            .GetTaskForUpdateAsync(
                                connection,
                                transaction,
                                projectContext.ProjectId,
                                request.TaskId,
                                token)
                            ?? throw new InvalidOperationException(
                                "The restored task could not be reloaded.");

                        await _progressRepository.InsertProgressTimestampAsync(
                            connection,
                            transaction,
                            progressTask,
                            newProgress,
                            task.Work,
                            legacyStatus,
                            rollup.Project.CurrentProgress,
                            occurredAtUtc,
                            token);
                    }

                    var eventId = Guid.NewGuid();

                    await _repository.InsertHistoryAsync(
                        connection,
                        transaction,
                        eventId,
                        request.CommandId,
                        correlationId,
                        task,
                        request.CommandCode,
                        execution,
                        transition.TargetState,
                        transition.TargetPhase,
                        newProgress,
                        newVersion,
                        currentUser.UserId,
                        occurredAtUtc,
                        request.Source,
                        request.Comment,
                        metadata,
                        token);

                    var commandResult = new TaskLifecycleCommandResult
                    {
                        CommandId = request.CommandId,
                        CorrelationId = correlationId,
                        Succeeded = true,
                        Code = ExecutionResultCodes.Succeeded,
                        Message = BuildSuccessMessage(request.CommandCode,
                            task.Name),
                        ProjectCode = projectContext.ProjectId,
                        TaskId = request.TaskId,
                        PreviousState = execution.State,
                        CurrentState = transition.TargetState,
                        PreviousPhase = execution.Phase,
                        CurrentPhase = transition.TargetPhase,
                        PreviousVersion = execution.Version,
                        CurrentVersion = newVersion,
                        PreviousProgress = task.Progress,
                        CurrentProgress = newProgress
                    };

                    var payload = JsonSerializer.Serialize(new
                    {
                        EventId = eventId,
                        request.CommandId,
                        CorrelationId = correlationId,
                        ProjectCode = projectContext.ProjectId,
                        request.TaskId,
                        TaskName = task.Name,
                        request.CommandCode,
                        PreviousState = execution.State.ToString(),
                        CurrentState = transition.TargetState.ToString(),
                        PreviousVersion = execution.Version,
                        CurrentVersion = newVersion,
                        PreviousProgress = task.Progress,
                        CurrentProgress = newProgress,
                        ProjectProgress = projectProgress,
                        PerformedByUserId = currentUser.UserId,
                        OccurredAtUtc = occurredAtUtc,
                        Metadata = JsonSerializer.Deserialize<object>(metadata)
                    }, JsonOptions);

                    await _repository.InsertOutboxAsync(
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
                        commandResult.Code,
                        commandResult.Message,
                        JsonSerializer.Serialize(
                            commandResult,
                            JsonOptions),
                        occurredAtUtc,
                        token);

                    return commandResult;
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
            _logger.LogError(ex,
                "Task lifecycle command failed. CommandId: {CommandId}, CommandCode: {CommandCode}, TaskId: {TaskId}",
                request.CommandId,
                request.CommandCode,
                request.TaskId);

            return Failure(request,
                ExecutionResultCodes.UnexpectedFailure,
                "The lifecycle command failed. No partial task update was committed.",
                projectContext.ProjectId,
                correlationId);
        }
    }

    private async Task SupersedeCompletionWorkflowAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskCompletionWorkflowRuntime workflow,
        LifecycleRequest lifecycle,
        string taskName,
        Guid correlationId,
        long newExecutionVersion,
        string userId,
        string appCode,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        const string lifecycleRoleCode = "LIFECYCLE_CANCEL";

        var resourceContactId = string.IsNullOrWhiteSpace(
            workflow.ResourceContactId)
                ? workflow.RequestedByUserId.Trim()
                : workflow.ResourceContactId.Trim();

        if (string.IsNullOrWhiteSpace(resourceContactId))
        {
            throw new InvalidOperationException(
                "The completion approval request has no valid " +
                "workflow user/contact identity.");
        }

        var reason =
            "The completion approval request was superseded " +
            "because the task was cancelled.";
        var supersededAtLevel = workflow.ApprovalLevel + 1;

        var finalized = await _completionWorkflowRepository
            .FinalizeRequestAsync(
                connection,
                transaction,
                workflow.RequestNo,
                workflow.RowVersion,
                "Superseded",
                supersededAtLevel,
                userId,
                lifecycleRoleCode,
                reason,
                occurredAtUtc,
                cancellationToken);

        if (finalized != 1)
        {
            throw new InvalidOperationException(
                "The completion approval request changed " +
                "concurrently during task cancellation.");
        }

        await _completionWorkflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            workflow.RequestNo,
            workflow.CurrentRoleCode,
            null,
            workflow.WorkflowCode,
            workflow.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _completionWorkflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            workflow.RequestNo,
            userId,
            workflow.WorkflowCode,
            appCode,
            action: "3",
            level: supersededAtLevel,
            roleName: workflow.CurrentRoleCode,
            roleCode: lifecycleRoleCode,
            comment: reason,
            cancellationToken: cancellationToken);

        var eventId = Guid.NewGuid();

        await _repository.InsertOutboxAsync(
            connection,
            transaction,
            eventId,
            lifecycle.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            TaskCompletionWorkflowCodes.ApprovalSupersededEvent,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    CommandId = lifecycle.CommandId,
                    CorrelationId = correlationId,
                    workflow.RequestNo,
                    workflow.ProjectCode,
                    workflow.TaskId,
                    TaskName = taskName,
                    workflow.WorkflowCode,
                    workflow.RequestedByUserId,
                    ExpectedVersion = workflow.SubmittedVersion,
                    CurrentVersion = newExecutionVersion,
                    CurrentState =
                        TaskExecutionState.Cancelled.ToString(),
                    SupersededByUserId = userId,
                    RoleCode = lifecycleRoleCode,
                    Reason = reason,
                    CancellationComment = lifecycle.Comment,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);
    }

    private async Task<IReadOnlyList<ExecutionValidationIssue>>
        EvaluateOperationalPolicyAsync(
            LifecycleRequest request,
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            TaskLifecycleTaskSnapshot task,
            TaskExecutionState targetState,
            CancellationToken cancellationToken)
    {
        var requiresReadiness =
            request.CommandCode == ExecutionCommandCodes.ResumeTask ||
            (request.CommandCode == ExecutionCommandCodes.UnblockTask &&
             targetState == TaskExecutionState.Executing) ||
            (request.CommandCode ==
             ExecutionCommandCodes.RestoreCancelledTask &&
             targetState == TaskExecutionState.Executing);

        if (!requiresReadiness)
            return Array.Empty<ExecutionValidationIssue>();

        var assignments = await _repository.GetAssignmentsForUpdateAsync(
            connection,
            transaction,
            projectCode,
            task.TaskId,
            cancellationToken);

        var parsed = LifecycleDependencyParser.Parse(task.Predecessor);
        var issues = new List<ExecutionValidationIssue>();

        foreach (var invalidToken in parsed.InvalidTokens)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "RESUME.DEPENDENCY_FORMAT_INVALID",
                Dimension = "Dependencies",
                Message = $"Invalid predecessor definition: {invalidToken}.",
                IsBlocking = true
            });
        }

        var predecessorIds = parsed.Dependencies
            .Select(item => item.TaskId)
            .Distinct()
            .ToArray();

        var predecessors = await _repository.GetPredecessorsForUpdateAsync(
            connection,
            transaction,
            projectCode,
            predecessorIds,
            cancellationToken);

        issues.AddRange(_resumePolicy.Evaluate(
            task,
            assignments,
            parsed.Dependencies,
            predecessors));

        return issues;
    }

    private TransitionResult ResolveTransition(
        LifecycleRequest request,
        TaskExecutionRecord execution,
        decimal currentProgress)
    {
        bool allowed;
        TaskExecutionState targetState;
        TaskExecutionPhase targetPhase;
        string? message;

        switch (request.CommandCode)
        {
            case ExecutionCommandCodes.PauseTask:
                allowed = _stateMachine.TryPause(execution.State,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            case ExecutionCommandCodes.ResumeTask:
                allowed = _stateMachine.TryResume(execution.State,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            case ExecutionCommandCodes.BlockTask:
                allowed = _stateMachine.TryBlock(execution.State,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            case ExecutionCommandCodes.UnblockTask:
                allowed = _stateMachine.TryUnblock(execution.State,
                    execution.PreviousOperationalState,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            case ExecutionCommandCodes.CancelTask:
                allowed = _stateMachine.TryCancel(execution.State,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            case ExecutionCommandCodes.RestoreCancelledTask:
                allowed = _stateMachine.TryRestoreCancelled(execution.State,
                    request.TargetProgress ?? currentProgress,
                    out targetState,
                    out targetPhase,
                    out message);
                break;

            default:
                allowed = false;
                targetState = execution.State;
                targetPhase = execution.Phase;
                message = "The lifecycle command is not supported.";
                break;
        }

        return new TransitionResult(allowed,
            targetState,
            targetPhase,
            message ?? string.Empty);
    }

    private static TaskLifecycleCommandResult? ValidateRequest(
        LifecycleRequest request)
    {
        if (request.CommandId == Guid.Empty ||
            request.TaskId <= 0 ||
            request.ExpectedVersion <= 0)
        {
            return Failure(request,
                ExecutionResultCodes.InvalidCommand,
                "A valid command ID, task ID and execution version are required.");
        }

        if (string.IsNullOrWhiteSpace(request.Source))
        {
            return Failure(request,
                ExecutionResultCodes.InvalidCommand,
                "Command source is required.");
        }

        if ((request.CommandCode is
                ExecutionCommandCodes.PauseTask or
                ExecutionCommandCodes.BlockTask or
                ExecutionCommandCodes.CancelTask) &&
            string.IsNullOrWhiteSpace(request.ReasonCode))
        {
            return Failure(request,
                ExecutionResultCodes.ReasonRequired,
                "A lifecycle reason code is required.");
        }

        if (request.CommandCode == ExecutionCommandCodes.PauseTask &&
            !TaskLifecycleReasonCodes.Pause.All.Contains(request.ReasonCode))
        {
            return Failure(request,
                ExecutionResultCodes.ReasonRequired,
                "Select a valid pause reason.");
        }

        if (request.CommandCode == ExecutionCommandCodes.BlockTask &&
            !TaskLifecycleReasonCodes.Block.All.Contains(request.ReasonCode))
        {
            return Failure(request,
                ExecutionResultCodes.ReasonRequired,
                "Select a valid block reason.");
        }

        if (request.CommandCode == ExecutionCommandCodes.CancelTask &&
            !TaskLifecycleReasonCodes.Cancel.All.Contains(request.ReasonCode))
        {
            return Failure(request,
                ExecutionResultCodes.ReasonRequired,
                "Select a valid cancellation reason.");
        }

        var comment = Normalize(request.Comment);
        if (request.CommandCode != ExecutionCommandCodes.ResumeTask &&
            comment.Length < MinimumCommentLength)
        {
            return Failure(request,
                ExecutionResultCodes.CommentRequired,
                $"Provide a command comment of at least {MinimumCommentLength} characters.");
        }

        if (comment.Length > MaximumCommentLength)
        {
            return Failure(request,
                ExecutionResultCodes.CommentRequired,
                $"The command comment cannot exceed {MaximumCommentLength:N0} characters.");
        }

        if (request.CommandCode == ExecutionCommandCodes.BlockTask &&
            !AllowedSeverities.Contains(request.Severity))
        {
            return Failure(request,
                ExecutionResultCodes.InvalidCommand,
                "Block severity must be Low, Medium, High or Critical.");
        }

        if (request.ExpectedResolutionAtUtc.HasValue &&
            request.ExpectedResolutionAtUtc.Value <= DateTime.UtcNow)
        {
            return Failure(request,
                ExecutionResultCodes.InvalidCommand,
                "The expected resume or resolution time must be in the future.");
        }

        if (request.CommandCode == ExecutionCommandCodes.CancelTask &&
            Normalize(request.ImpactStatement).Length < MinimumCommentLength)
        {
            return Failure(request,
                ExecutionResultCodes.CommentRequired,
                "Provide a cancellation impact statement.");
        }

        if (request.CommandCode ==
            ExecutionCommandCodes.RestoreCancelledTask &&
            request.TargetProgress is null or < 0m or >= 100m)
        {
            return Failure(request,
                ExecutionResultCodes.InvalidCommand,
                "Restored progress must be between 0% and less than 100%.");
        }

        return null;
    }

    private async Task<TaskLifecycleCommandResult> RejectAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskLifecycleCommandResult result,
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

    private static TaskLifecycleCommandResult ResolveExisting(
        LifecycleRequest request,
        Guid correlationId,
        string projectCode,
        TaskProgressCommandJournalRecord existing)
    {
        if (!string.IsNullOrWhiteSpace(existing.ResultJson))
        {
            try
            {
                var parsed = JsonSerializer.Deserialize<TaskLifecycleCommandResult>(
                    existing.ResultJson,
                    JsonOptions);

                if (parsed is not null)
                    return parsed;
            }
            catch (JsonException)
            {
            }
        }

        return Failure(request,
            ExecutionResultCodes.CommandInProgress,
            $"Command {request.CommandId} already exists with status '{existing.CommandStatus}'.",
            projectCode,
            correlationId);
    }

    private static TaskLifecycleCommandResult Failure(
        LifecycleRequest request,
        string code,
        string message,
        string projectCode = "",
        Guid? correlationId = null,
        TaskLifecycleTaskSnapshot? task = null,
        TaskExecutionRecord? execution = null,
        IReadOnlyList<ExecutionValidationIssue>? issues = null)
    {
        var commandId = request.CommandId == Guid.Empty
            ? Guid.NewGuid()
            : request.CommandId;

        return new TaskLifecycleCommandResult
        {
            CommandId = commandId,
            CorrelationId = correlationId ??
                (request.CorrelationId == Guid.Empty
                    ? commandId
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
            PreviousProgress = task?.Progress,
            CurrentProgress = task?.Progress,
            Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
        };
    }

    private static string ResolveLegacyStatus(
        string commandCode,
        TaskExecutionState state) => commandCode switch
        {
            ExecutionCommandCodes.PauseTask => "Paused",
            ExecutionCommandCodes.ResumeTask => "In Progress",
            ExecutionCommandCodes.BlockTask => "Blocked",
            ExecutionCommandCodes.UnblockTask =>
                state == TaskExecutionState.Paused ? "Paused" : "In Progress",
            ExecutionCommandCodes.CancelTask => "Cancelled",
            ExecutionCommandCodes.RestoreCancelledTask =>
                state == TaskExecutionState.Prepared ? "Not Started" : "In Progress",
            _ => state.ToString()
        };

    private static TaskExecutionState? ResolvePreviousOperationalState(
        string commandCode,
        TaskExecutionRecord execution) => commandCode switch
        {
            ExecutionCommandCodes.BlockTask => execution.State,
            ExecutionCommandCodes.CancelTask => execution.State,
            ExecutionCommandCodes.PauseTask => TaskExecutionState.Executing,
            ExecutionCommandCodes.UnblockTask => null,
            ExecutionCommandCodes.ResumeTask => null,
            ExecutionCommandCodes.RestoreCancelledTask => null,
            _ => execution.PreviousOperationalState
        };

    private static string? ResolveReasonCode(LifecycleRequest request) =>
        request.CommandCode switch
        {
            ExecutionCommandCodes.UnblockTask => "Resolved",
            ExecutionCommandCodes.ResumeTask => "Resumed",
            ExecutionCommandCodes.RestoreCancelledTask => "Restored",
            _ => NormalizeOptional(request.ReasonCode)
        };


    private static DateTime? ResolvePausedAtUtc(
        string commandCode,
        TaskExecutionRecord execution,
        TaskExecutionState targetState,
        DateTime occurredAtUtc)
    {
        if (commandCode == ExecutionCommandCodes.PauseTask)
            return occurredAtUtc;

        if (commandCode == ExecutionCommandCodes.BlockTask &&
            execution.State == TaskExecutionState.Paused)
        {
            return execution.PausedAtUtc ?? occurredAtUtc;
        }

        if (commandCode == ExecutionCommandCodes.UnblockTask &&
            targetState == TaskExecutionState.Paused)
        {
            return execution.PausedAtUtc ?? occurredAtUtc;
        }

        return null;
    }

    private static string? ResolveVerificationStatus(string commandCode) =>
        commandCode switch
        {
            ExecutionCommandCodes.CancelTask => "Cancelled",
            ExecutionCommandCodes.RestoreCancelledTask => null,
            _ => null
        };

    private static string BuildMetadata(
        LifecycleRequest request,
        TaskExecutionRecord execution,
        TaskExecutionState targetState,
        decimal newProgress)
    {
        return JsonSerializer.Serialize(new
        {
            request.ReasonCode,
            request.Severity,
            request.OwnerUserId,
            request.ExpectedResolutionAtUtc,
            request.EvidenceReference,
            request.ImpactStatement,
            PreviousOperationalState = execution.PreviousOperationalState?.ToString(),
            TargetState = targetState.ToString(),
            TargetProgress = newProgress
        }, JsonOptions);
    }

    private static string BuildSuccessMessage(
        string commandCode,
        string taskName) => commandCode switch
        {
            ExecutionCommandCodes.PauseTask =>
                $"{taskName} was paused successfully.",
            ExecutionCommandCodes.ResumeTask =>
                $"{taskName} resumed execution successfully.",
            ExecutionCommandCodes.BlockTask =>
                $"{taskName} was marked as blocked.",
            ExecutionCommandCodes.UnblockTask =>
                $"{taskName} was unblocked successfully.",
            ExecutionCommandCodes.CancelTask =>
                $"{taskName} was cancelled.",
            ExecutionCommandCodes.RestoreCancelledTask =>
                $"{taskName} was restored from cancellation.",
            _ => "The task lifecycle command completed successfully."
        };


    private static DateTime? NormalizeUtc(DateTime? value)
    {
        if (!value.HasValue)
            return null;

        return value.Value.Kind switch
        {
            DateTimeKind.Utc => value.Value,
            DateTimeKind.Local => value.Value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                    value.Value,
                    DateTimeKind.Utc)
        };
    }

    private static string Normalize(string? value) =>
        value?.Trim() ?? string.Empty;

    private static string? NormalizeOptional(string? value) =>
        string.IsNullOrWhiteSpace(value) ? null : value.Trim();

    private sealed record LifecycleRequest
    {
        public Guid CommandId { get; init; }
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public string CommandCode { get; init; } = string.Empty;
        public string EventType { get; init; } = string.Empty;
        public UserAccessRight RequiredRight { get; init; }
        public string ReasonCode { get; init; } = string.Empty;
        public string Comment { get; init; } = string.Empty;
        public string Severity { get; init; } = string.Empty;
        public string? OwnerUserId { get; init; }
        public DateTime? ExpectedResolutionAtUtc { get; init; }
        public string? EvidenceReference { get; init; }
        public string ImpactStatement { get; init; } = string.Empty;
        public decimal? TargetProgress { get; init; }
        public string Source { get; init; } = string.Empty;
        public string RequestJson { get; init; } = string.Empty;
    }

    private sealed record TransitionResult(
        bool Allowed,
        TaskExecutionState TargetState,
        TaskExecutionPhase TargetPhase,
        string Message);
}
