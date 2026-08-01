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
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Services;

/// <summary>
/// Workflow-gated replacement for the direct completion-verification service.
/// Intermediate approval changes only the workflow request. Final approval or
/// rejection changes the task, execution state, history, rollups and outbox in
/// the same tenant-database transaction as the workflow finalization.
/// </summary>
public sealed class TaskCompletionApprovalCommandService
    : ITaskCompletionVerificationCommandService
{
    private const string TaskRightCode = "taskmanagement";
    private const int MinimumCommentLength = 5;
    private const int MaximumCommentLength = 2000;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactions;
    private readonly ITaskCompletionWorkflowRepository _workflowRepository;
    private readonly ITaskProgressRepository _progressRepository;
    private readonly ITaskRollupService _rollupService;
    private readonly ITaskProgressPolicy _progressPolicy;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly IWorkflowService _workflowService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProjectContextService _projectContextService;
    private readonly PermissionHelper _permissionHelper;
    private readonly ILogger<TaskCompletionApprovalCommandService> _logger;

    public TaskCompletionApprovalCommandService(
        IDatabaseTransactionRunner transactions,
        ITaskCompletionWorkflowRepository workflowRepository,
        ITaskProgressRepository progressRepository,
        ITaskRollupService rollupService,
        ITaskProgressPolicy progressPolicy,
        IExecutionStateMachine stateMachine,
        IWorkflowService workflowService,
        ICurrentUserService currentUserService,
        IProjectContextService projectContextService,
        PermissionHelper permissionHelper,
        ILogger<TaskCompletionApprovalCommandService> logger)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
        _workflowRepository = workflowRepository
            ?? throw new ArgumentNullException(
                nameof(workflowRepository));
        _progressRepository = progressRepository
            ?? throw new ArgumentNullException(
                nameof(progressRepository));
        _rollupService = rollupService
            ?? throw new ArgumentNullException(nameof(rollupService));
        _progressPolicy = progressPolicy
            ?? throw new ArgumentNullException(nameof(progressPolicy));
        _stateMachine = stateMachine
            ?? throw new ArgumentNullException(nameof(stateMachine));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(
                nameof(currentUserService));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(
                nameof(projectContextService));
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

        return ExecuteAsync(
            new DecisionRequest
            {
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                TaskId = command.TaskId,
                ExpectedVersion = command.ExpectedVersion,
                Approve = true,
                Comment = command.VerificationComment,
                Source = command.Source,
                CommandCode =
                    TaskCompletionWorkflowCodes.ApproveCommand,
                RequestJson = JsonSerializer.Serialize(
                    command,
                    JsonOptions)
            },
            cancellationToken);
    }

    public Task<ProgressCommandResult> ReturnForReworkAsync(
        ReturnTaskForReworkCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        return ExecuteAsync(
            new DecisionRequest
            {
                CommandId = command.CommandId,
                CorrelationId = command.CorrelationId,
                TaskId = command.TaskId,
                ExpectedVersion = command.ExpectedVersion,
                Approve = false,
                ReasonCode = command.ReasonCode,
                Comment = command.DecisionComment,
                Source = command.Source,
                CommandCode =
                    TaskCompletionWorkflowCodes.RejectCommand,
                RequestJson = JsonSerializer.Serialize(
                    command,
                    JsonOptions)
            },
            cancellationToken);
    }

    private async Task<ProgressCommandResult> ExecuteAsync(
        DecisionRequest request,
        CancellationToken cancellationToken)
    {
        var invalid = Validate(request);
        if (invalid is not null)
            return invalid;

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return Failure(
                request,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        var project = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!project.HasProject || project.IsAllProjects)
        {
            return Failure(
                request,
                ExecutionResultCodes.ProjectRequired,
                "Select the task's specific project before applying " +
                "a completion approval decision.");
        }

        if (!await _permissionHelper.HasPermissionAsync(
                TaskRightCode,
                UserAccessRight.Approve,
                cancellationToken))
        {
            return Failure(
                request,
                ExecutionResultCodes.AccessDenied,
                "You do not have permission to approve task completion.",
                project.ProjectId);
        }

        string roleCode;
        try
        {
            roleCode = await _workflowService
                .GetCurrentUserWorkflowRoleCodeAsync();
            roleCode = roleCode.Trim();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Completion decision denied because the user has " +
                "no workflow role. UserId: {UserId}",
                currentUser.UserId);

            return Failure(
                request,
                ExecutionResultCodes.NotCurrentWorkflowApprover,
                "You are not assigned a workflow approval role.",
                project.ProjectId);
        }

        var correlationId = request.CorrelationId == Guid.Empty
            ? request.CommandId
            : request.CorrelationId;

        try
        {
            return await _transactions.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existing = await _progressRepository
                        .GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            request.CommandId,
                            token);

                    if (existing is not null)
                        return ResolveExisting(request, existing);

                    var workflowRequest = await _workflowRepository
                        .GetPendingRequestForTaskForUpdateAsync(
                            connection,
                            transaction,
                            project.ProjectId,
                            request.TaskId,
                            token);

                    if (workflowRequest is null)
                    {
                        return Failure(
                            request,
                            TaskCompletionWorkflowCodes.RequestNotFound,
                            "The task has no pending completion approval " +
                            "request.",
                            project.ProjectId,
                            correlationId);
                    }

                    var inserted = await _progressRepository
                        .TryInsertCommandAsync(
                            connection,
                            transaction,
                            new TaskProgressCommandEnvelope
                            {
                                CommandId = request.CommandId,
                                CorrelationId = correlationId,
                                ProjectCode = project.ProjectId,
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
                        var concurrent = await _progressRepository
                            .GetCommandForUpdateAsync(
                                connection,
                                transaction,
                                request.CommandId,
                                token);

                        return concurrent is null
                            ? Failure(
                                request,
                                ExecutionResultCodes.CommandInProgress,
                                "The completion decision is already " +
                                "being processed.",
                                project.ProjectId,
                                correlationId)
                            : ResolveExisting(request, concurrent);
                    }

                    var authorizationFailure =
                        await ValidateWorkflowAuthorityAsync(
                            request,
                            workflowRequest,
                            roleCode,
                            project.ProjectId,
                            correlationId);

                    if (authorizationFailure is not null)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            authorizationFailure,
                            token);
                    }

                    var task = await _progressRepository
                        .GetTaskForUpdateAsync(
                            connection,
                            transaction,
                            project.ProjectId,
                            request.TaskId,
                            token);

                    var execution = await _progressRepository
                        .GetExecutionStateForUpdateAsync(
                            connection,
                            transaction,
                            project.ProjectId,
                            request.TaskId,
                            token);

                    if (task is null || execution is null)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            Failure(
                                request,
                                ExecutionResultCodes.TaskNotFound,
                                "The task or execution state was not found.",
                                project.ProjectId,
                                correlationId),
                            token);
                    }

                    if (request.ExpectedVersion !=
                            workflowRequest.SubmittedVersion)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            FromCurrent(
                                request,
                                task,
                                execution,
                                ExecutionResultCodes.ConcurrencyConflict,
                                "Refresh the approval item before deciding. " +
                                $"Submitted version is " +
                                $"{workflowRequest.SubmittedVersion}, but " +
                                $"the command expected " +
                                $"{request.ExpectedVersion}.",
                                correlationId),
                            token);
                    }

                    if (execution.Version !=
                            workflowRequest.SubmittedVersion ||
                        execution.State != TaskExecutionState.Verifying)
                    {
                        return await SupersedeAsync(
                            connection,
                            transaction,
                            request,
                            workflowRequest,
                            task,
                            execution,
                            currentUser.UserId,
                            currentUser.AppCode,
                            roleCode,
                            correlationId,
                            token);
                    }

                    var level = await _workflowService.GetRoleLevelAsync(
                        workflowRequest.WorkflowCode,
                        roleCode);

                    if (level <= 0)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            FromCurrent(
                                request,
                                task,
                                execution,
                                ExecutionResultCodes
                                    .NotCurrentWorkflowApprover,
                                "The current workflow role has no " +
                                "configured approval level.",
                                correlationId),
                            token);
                    }

                    var nextRole = request.Approve
                        ? await _workflowService.GetNextRoleAsync(
                            workflowRequest.WorkflowCode,
                            roleCode)
                        : null;

                    if (string.Equals(
                            nextRole,
                            roleCode,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        throw new InvalidOperationException(
                            "The completion workflow resolves its " +
                            "current role as the next approval role.");
                    }

                    var resourceContactId = ResolveResourceContactId(
                        workflowRequest.ResourceContactId,
                        workflowRequest.RequestedByUserId,
                        currentUser.UserId);

                    var occurredAtUtc = DateTime.UtcNow;

                    if (!request.Approve)
                    {
                        return await FinalizeRejectedAsync(
                            connection,
                            transaction,
                            request,
                            workflowRequest,
                            task,
                            execution,
                            currentUser.UserId,
                            currentUser.AppCode,
                            roleCode,
                            level,
                            resourceContactId,
                            correlationId,
                            occurredAtUtc,
                            token);
                    }

                    if (!string.IsNullOrWhiteSpace(nextRole))
                    {
                        return await AdvanceAsync(
                            connection,
                            transaction,
                            request,
                            workflowRequest,
                            task,
                            execution,
                            currentUser.UserId,
                            currentUser.AppCode,
                            roleCode,
                            level,
                            nextRole,
                            resourceContactId,
                            correlationId,
                            occurredAtUtc,
                            token);
                    }

                    return await FinalizeApprovedAsync(
                        connection,
                        transaction,
                        request,
                        workflowRequest,
                        task,
                        execution,
                        currentUser.UserId,
                        currentUser.AppCode,
                        roleCode,
                        level,
                        resourceContactId,
                        correlationId,
                        occurredAtUtc,
                        token);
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
                "Completion workflow decision failed. CommandId: " +
                "{CommandId}, TaskId: {TaskId}",
                request.CommandId,
                request.TaskId);

            return Failure(
                request,
                ExecutionResultCodes.UnexpectedFailure,
                "The completion decision failed. No partial workflow " +
                "or task update was committed.",
                project.ProjectId,
                correlationId);
        }
    }

    private async Task<ProgressCommandResult?>
        ValidateWorkflowAuthorityAsync(
            DecisionRequest request,
            TaskCompletionWorkflowRuntime workflowRequest,
            string roleCode,
            string projectCode,
            Guid correlationId)
    {
        if (!string.Equals(
                workflowRequest.RequestStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase))
        {
            return Failure(
                request,
                TaskCompletionWorkflowCodes.RequestNotPending,
                $"The completion request is already " +
                $"{workflowRequest.RequestStatus}.",
                projectCode,
                correlationId);
        }

        if (!string.Equals(
                workflowRequest.CurrentRoleCode,
                roleCode,
                StringComparison.OrdinalIgnoreCase) ||
            !string.Equals(
                workflowRequest.PendingRoleCode,
                roleCode,
                StringComparison.OrdinalIgnoreCase))
        {
            return Failure(
                request,
                ExecutionResultCodes.NotCurrentWorkflowApprover,
                "You are not the current workflow approver for " +
                "this completion request.",
                projectCode,
                correlationId);
        }

        if (!await _workflowService.WorkflowContainsRoleAsync(
                workflowRequest.WorkflowCode,
                roleCode))
        {
            return Failure(
                request,
                ExecutionResultCodes.NotCurrentWorkflowApprover,
                "Your role is not part of the configured " +
                "completion workflow.",
                projectCode,
                correlationId);
        }

        return null;
    }

    private async Task<ProgressCommandResult> AdvanceAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        DecisionRequest decision,
        TaskCompletionWorkflowRuntime workflow,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        string userId,
        string appCode,
        string roleCode,
        int level,
        string nextRole,
        string resourceContactId,
        Guid correlationId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var advanced = await _workflowRepository.AdvanceRequestAsync(
            connection,
            transaction,
            workflow.RequestNo,
            workflow.RowVersion,
            nextRole,
            level,
            userId,
            roleCode,
            decision.Comment,
            occurredAtUtc,
            cancellationToken);

        if (advanced != 1)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.ConcurrencyConflict,
                    "The completion request changed concurrently.",
                    correlationId),
                cancellationToken);
        }

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            workflow.RequestNo,
            roleCode,
            nextRole,
            workflow.WorkflowCode,
            workflow.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            workflow.RequestNo,
            userId,
            workflow.WorkflowCode,
            appCode,
            action: "1",
            level: level,
            roleName: roleCode,
            roleCode: roleCode,
            comment: decision.Comment,
            cancellationToken: cancellationToken);

        var eventId = Guid.NewGuid();
        await _progressRepository.InsertOutboxEventAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            TaskCompletionWorkflowCodes.ApprovalAdvancedEvent,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    CommandId = decision.CommandId,
                    CorrelationId = correlationId,
                    workflow.RequestNo,
                    workflow.ProjectCode,
                    workflow.TaskId,
                    TaskName = task.Name,
                    workflow.WorkflowCode,
                    ApprovedLevel = level,
                    ApprovedRoleCode = roleCode,
                    CurrentRoleCode = nextRole,
                    NextRoleCode = nextRole,
                    ApprovedByUserId = userId,
                    Comment = decision.Comment,
                    Version = execution.Version,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        var result = Success(
            decision,
            workflow.ProjectCode,
            task,
            execution,
            correlationId,
            $"Completion request {workflow.RequestNo} was approved " +
            $"at level {level} and moved to {nextRole}.");

        await CompleteCommandAsync(
            connection,
            transaction,
            result,
            "Completed",
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<ProgressCommandResult> FinalizeApprovedAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        DecisionRequest decision,
        TaskCompletionWorkflowRuntime workflow,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        string userId,
        string appCode,
        string roleCode,
        int level,
        string resourceContactId,
        Guid correlationId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        if (!_stateMachine.TryVerifyCompletion(
                execution.State,
                out var targetState,
                out var targetPhase,
                out var transitionMessage))
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.InvalidState,
                    transitionMessage ??
                    "The task cannot be completed from its current state.",
                    correlationId),
                cancellationToken);
        }

        var submission = await _progressRepository
            .GetCurrentVerificationSubmissionForUpdateAsync(
                connection,
                transaction,
                workflow.ProjectCode,
                workflow.TaskId,
                execution.Version,
                cancellationToken);

        if (submission is null ||
            submission.SubmissionCommandId !=
                workflow.SubmissionCommandId)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.VerificationSubmissionNotFound,
                    "The workflow submission no longer matches the " +
                    "active verification state.",
                    correlationId),
                cancellationToken);
        }

        var isParent = await _progressRepository.HasChildTasksAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            cancellationToken);

        var assignments = await _progressRepository
            .GetAssignmentsForUpdateAsync(
                connection,
                transaction,
                workflow.ProjectCode,
                workflow.TaskId,
                cancellationToken);

        var dependencies = TaskDependencyParser.Parse(task.Predecessor);
        var predecessorIds = dependencies.Dependencies
            .Select(item => item.TaskId)
            .Distinct()
            .ToArray();

        var predecessors = await _progressRepository
            .GetPredecessorsForUpdateAsync(
                connection,
                transaction,
                workflow.ProjectCode,
                predecessorIds,
                cancellationToken);

        var policy = _progressPolicy.Evaluate(
            TaskProgressOperation.VerifyCompletion,
            task,
            execution,
            isParent,
            task.Progress,
            task.Work,
            task.Notes,
            assignments,
            dependencies,
            predecessors);

        if (!policy.IsAllowed)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.VerificationPolicyFailed,
                    "The task no longer satisfies completion policy.",
                    correlationId,
                    policy.Issues),
                cancellationToken);
        }

        var taskRows = await _progressRepository.UpdateTaskAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            100m,
            policy.NormalizedWork,
            policy.NormalizedNotes,
            "Completed",
            cancellationToken);

        if (taskRows != 1)
            throw new InvalidOperationException(
                "The task completion update failed.");

        var stateRows = await _progressRepository.UpdateExecutionStateAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            execution.Version,
            targetState,
            targetPhase,
            "Verified",
            decision.CommandId,
            TaskCompletionWorkflowCodes.ApproveCommand,
            userId,
            occurredAtUtc,
            cancellationToken);

        if (stateRows != 1)
            throw new InvalidOperationException(
                "The execution state changed concurrently.");

        var newVersion = execution.Version + 1;
        var eventId = Guid.NewGuid();
        var metadata = JsonSerializer.Serialize(
            new
            {
                workflow.RequestNo,
                workflow.WorkflowCode,
                workflow.SubmissionCommandId,
                ApprovedAtLevel = level,
                ApprovedByRole = roleCode,
                ApprovedByUserId = userId
            },
            JsonOptions);

        await _progressRepository.InsertExecutionHistoryAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            TaskCompletionWorkflowCodes.ApproveCommand,
            execution.State,
            targetState,
            execution.Phase,
            targetPhase,
            task.Progress,
            100m,
            execution.Version,
            newVersion,
            userId,
            occurredAtUtc,
            decision.Source,
            decision.Comment,
            metadata,
            cancellationToken);

        var rollup = await _rollupService.RecalculateAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            decision.CommandId,
            correlationId,
            userId,
            decision.Source,
            occurredAtUtc,
            cancellationToken);

        await _progressRepository.InsertProgressTimestampAsync(
            connection,
            transaction,
            task,
            100m,
            policy.NormalizedWork,
            "Completed",
            rollup.Project.CurrentProgress,
            occurredAtUtc,
            cancellationToken);

        await FinalizeWorkflowAsync(
            connection,
            transaction,
            workflow,
            "Approved",
            userId,
            appCode,
            roleCode,
            level,
            resourceContactId,
            decision.Comment,
            occurredAtUtc,
            cancellationToken);

        var result = new ProgressCommandResult
        {
            CommandId = decision.CommandId,
            CorrelationId = correlationId,
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            Message =
                $"{task.Name} was completed after final workflow approval.",
            ProjectCode = workflow.ProjectCode,
            TaskId = workflow.TaskId,
            PreviousState = execution.State,
            CurrentState = targetState,
            PreviousPhase = execution.Phase,
            CurrentPhase = targetPhase,
            PreviousVersion = execution.Version,
            CurrentVersion = newVersion,
            PreviousProgress = task.Progress,
            CurrentProgress = 100m,
            ProjectProgress = rollup.Project.CurrentProgress,
            ParentRollups = rollup.Parents,
            Issues = policy.Issues
        };

        await _progressRepository.InsertOutboxEventAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            ExecutionEventTypes.TaskCompletionVerified,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    CommandId = decision.CommandId,
                    CorrelationId = correlationId,
                    workflow.RequestNo,
                    workflow.ProjectCode,
                    workflow.TaskId,
                    TaskName = task.Name,
                    workflow.WorkflowCode,
                    ApprovedLevel = level,
                    ApprovedRoleCode = roleCode,
                    ApprovedByUserId = userId,
                    VerificationComment = decision.Comment,
                    PreviousState = execution.State.ToString(),
                    CurrentState = targetState.ToString(),
                    PreviousProgress = task.Progress,
                    CurrentProgress = 100m,
                    PreviousVersion = execution.Version,
                    Version = newVersion,
                    ParentRollups = rollup.Parents,
                    ProjectProgress = rollup.Project,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        await CompleteCommandAsync(
            connection,
            transaction,
            result,
            "Completed",
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<ProgressCommandResult> FinalizeRejectedAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        DecisionRequest decision,
        TaskCompletionWorkflowRuntime workflow,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        string userId,
        string appCode,
        string roleCode,
        int level,
        string resourceContactId,
        Guid correlationId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        if (!_stateMachine.TryReturnForRework(
                execution.State,
                out var targetState,
                out var targetPhase,
                out var transitionMessage))
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.InvalidState,
                    transitionMessage ??
                    "The task cannot be returned for rework.",
                    correlationId),
                cancellationToken);
        }

        var submission = await _progressRepository
            .GetCurrentVerificationSubmissionForUpdateAsync(
                connection,
                transaction,
                workflow.ProjectCode,
                workflow.TaskId,
                execution.Version,
                cancellationToken);

        if (submission is null ||
            submission.SubmissionCommandId !=
                workflow.SubmissionCommandId)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                FromCurrent(
                    decision,
                    task,
                    execution,
                    ExecutionResultCodes.VerificationSubmissionNotFound,
                    "The active verification submission could not be found.",
                    correlationId),
                cancellationToken);
        }

        var restoredProgress = decimal.Round(
            workflow.PreviousProgress,
            4,
            MidpointRounding.AwayFromZero);

        var taskRows = await _progressRepository.UpdateTaskAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            restoredProgress,
            task.Work,
            task.Notes,
            "Rework Required",
            cancellationToken);

        if (taskRows != 1)
            throw new InvalidOperationException(
                "The task could not be returned to delivery.");

        var stateRows = await _progressRepository.UpdateExecutionStateAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            execution.Version,
            targetState,
            targetPhase,
            "Returned",
            decision.CommandId,
            TaskCompletionWorkflowCodes.RejectCommand,
            userId,
            occurredAtUtc,
            cancellationToken);

        if (stateRows != 1)
            throw new InvalidOperationException(
                "The execution state changed concurrently.");

        var newVersion = execution.Version + 1;
        var eventId = Guid.NewGuid();
        var metadata = JsonSerializer.Serialize(
            new
            {
                workflow.RequestNo,
                workflow.WorkflowCode,
                workflow.SubmissionCommandId,
                decision.ReasonCode,
                RejectedAtLevel = level,
                RejectedByRole = roleCode,
                RejectedByUserId = userId,
                RestoredProgress = restoredProgress
            },
            JsonOptions);

        await _progressRepository.InsertExecutionHistoryAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            TaskCompletionWorkflowCodes.RejectCommand,
            execution.State,
            targetState,
            execution.Phase,
            targetPhase,
            task.Progress,
            restoredProgress,
            execution.Version,
            newVersion,
            userId,
            occurredAtUtc,
            decision.Source,
            decision.Comment,
            metadata,
            cancellationToken);

        var rollup = await _rollupService.RecalculateAsync(
            connection,
            transaction,
            workflow.ProjectCode,
            workflow.TaskId,
            decision.CommandId,
            correlationId,
            userId,
            decision.Source,
            occurredAtUtc,
            cancellationToken);

        await _progressRepository.InsertProgressTimestampAsync(
            connection,
            transaction,
            task,
            restoredProgress,
            task.Work,
            "Rework Required",
            rollup.Project.CurrentProgress,
            occurredAtUtc,
            cancellationToken);

        await FinalizeWorkflowAsync(
            connection,
            transaction,
            workflow,
            "Rejected",
            userId,
            appCode,
            roleCode,
            level,
            resourceContactId,
            decision.Comment,
            occurredAtUtc,
            cancellationToken);

        var result = new ProgressCommandResult
        {
            CommandId = decision.CommandId,
            CorrelationId = correlationId,
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            Message = $"{task.Name} was returned for rework.",
            ProjectCode = workflow.ProjectCode,
            TaskId = workflow.TaskId,
            PreviousState = execution.State,
            CurrentState = targetState,
            PreviousPhase = execution.Phase,
            CurrentPhase = targetPhase,
            PreviousVersion = execution.Version,
            CurrentVersion = newVersion,
            PreviousProgress = task.Progress,
            CurrentProgress = restoredProgress,
            ProjectProgress = rollup.Project.CurrentProgress,
            ParentRollups = rollup.Parents
        };

        await _progressRepository.InsertOutboxEventAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            ExecutionEventTypes.TaskReturnedForRework,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    CommandId = decision.CommandId,
                    CorrelationId = correlationId,
                    workflow.RequestNo,
                    workflow.ProjectCode,
                    workflow.TaskId,
                    TaskName = task.Name,
                    workflow.WorkflowCode,
                    RejectedLevel = level,
                    RejectedRoleCode = roleCode,
                    ReturnedByUserId = userId,
                    decision.ReasonCode,
                    DecisionComment = decision.Comment,
                    PreviousProgress = task.Progress,
                    RestoredProgress = restoredProgress,
                    PreviousVersion = execution.Version,
                    Version = newVersion,
                    ParentRollups = rollup.Parents,
                    ProjectProgress = rollup.Project,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        await CompleteCommandAsync(
            connection,
            transaction,
            result,
            "Completed",
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<ProgressCommandResult> SupersedeAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        DecisionRequest decision,
        TaskCompletionWorkflowRuntime workflow,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        string userId,
        string appCode,
        string roleCode,
        Guid correlationId,
        CancellationToken cancellationToken)
    {
        var level = await _workflowService.GetRoleLevelAsync(
            workflow.WorkflowCode,
            roleCode);
        var resourceContactId = ResolveResourceContactId(
            workflow.ResourceContactId,
            workflow.RequestedByUserId,
            userId);
        var occurredAtUtc = DateTime.UtcNow;
        var message =
            "The task changed after completion submission. " +
            "The approval request was superseded.";

        await FinalizeWorkflowAsync(
            connection,
            transaction,
            workflow,
            "Superseded",
            userId,
            appCode,
            roleCode,
            level,
            resourceContactId,
            message,
            occurredAtUtc,
            cancellationToken,
            action: "3");

        var eventId = Guid.NewGuid();
        await _progressRepository.InsertOutboxEventAsync(
            connection,
            transaction,
            eventId,
            decision.CommandId,
            correlationId,
            workflow.ProjectCode,
            workflow.TaskId,
            TaskCompletionWorkflowCodes.ApprovalSupersededEvent,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    CommandId = decision.CommandId,
                    CorrelationId = correlationId,
                    workflow.RequestNo,
                    workflow.ProjectCode,
                    workflow.TaskId,
                    TaskName = task.Name,
                    workflow.WorkflowCode,
                    workflow.RequestedByUserId,
                    ExpectedVersion = workflow.SubmittedVersion,
                    CurrentVersion = execution.Version,
                    CurrentState = execution.State.ToString(),
                    SupersededByUserId = userId,
                    RoleCode = roleCode,
                    Reason = message,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        var result = FromCurrent(
            decision,
            task,
            execution,
            ExecutionResultCodes.ConcurrencyConflict,
            message,
            correlationId);

        await CompleteCommandAsync(
            connection,
            transaction,
            result,
            "Rejected",
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task FinalizeWorkflowAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskCompletionWorkflowRuntime workflow,
        string status,
        string userId,
        string appCode,
        string roleCode,
        int level,
        string resourceContactId,
        string comment,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken,
        string? action = null)
    {
        var finalized = await _workflowRepository.FinalizeRequestAsync(
            connection,
            transaction,
            workflow.RequestNo,
            workflow.RowVersion,
            status,
            level,
            userId,
            roleCode,
            comment,
            occurredAtUtc,
            cancellationToken);

        if (finalized != 1)
            throw new InvalidOperationException(
                "The completion request changed concurrently.");

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            workflow.RequestNo,
            roleCode,
            null,
            workflow.WorkflowCode,
            workflow.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            workflow.RequestNo,
            userId,
            workflow.WorkflowCode,
            appCode,
            action ?? (status == "Rejected" ? "2" : "1"),
            level,
            roleCode,
            roleCode,
            comment,
            cancellationToken);
    }

    private async Task<ProgressCommandResult> RejectCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ProgressCommandResult result,
        CancellationToken cancellationToken)
    {
        await CompleteCommandAsync(
            connection,
            transaction,
            result,
            "Rejected",
            DateTime.UtcNow,
            cancellationToken);
        return result;
    }

    private Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        ProgressCommandResult result,
        string status,
        DateTime completedAtUtc,
        CancellationToken cancellationToken) =>
        _progressRepository.CompleteCommandAsync(
            connection,
            transaction,
            result.CommandId,
            status,
            result.Code,
            result.Message,
            JsonSerializer.Serialize(result, JsonOptions),
            completedAtUtc,
            cancellationToken);

    private static ProgressCommandResult? Validate(
        DecisionRequest request)
    {
        if (request.CommandId == Guid.Empty ||
            request.TaskId <= 0 ||
            request.ExpectedVersion <= 0 ||
            string.IsNullOrWhiteSpace(request.Source))
        {
            return Failure(
                request,
                ExecutionResultCodes.InvalidCommand,
                "A command ID, task, execution version and source " +
                "are required.");
        }

        var comment = request.Comment?.Trim() ?? string.Empty;
        if (comment.Length is < MinimumCommentLength or
            > MaximumCommentLength)
        {
            return Failure(
                request,
                ExecutionResultCodes.DecisionCommentRequired,
                $"Provide a decision comment between " +
                $"{MinimumCommentLength} and " +
                $"{MaximumCommentLength:N0} characters.");
        }

        if (!request.Approve &&
            !CompletionVerificationReasonCodes.All.Contains(
                request.ReasonCode?.Trim() ?? string.Empty))
        {
            return Failure(
                request,
                ExecutionResultCodes.ReworkReasonRequired,
                "Select a valid return-for-rework reason.");
        }

        return null;
    }

    private static ProgressCommandResult ResolveExisting(
        DecisionRequest request,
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
            }
        }

        return Failure(
            request,
            ExecutionResultCodes.CommandInProgress,
            $"Command {request.CommandId} already exists with " +
            $"status '{existing.CommandStatus}'.");
    }

    private static string ResolveResourceContactId(
        params string?[] candidates)
    {
        var contactId = candidates
            .FirstOrDefault(value =>
                !string.IsNullOrWhiteSpace(value))?
            .Trim();

        if (string.IsNullOrWhiteSpace(contactId))
        {
            throw new InvalidOperationException(
                "The workflow request has no user/contact identity.");
        }

        if (contactId.Length > 50)
        {
            throw new InvalidOperationException(
                "The workflow user/contact identity exceeds 50 characters.");
        }

        return contactId;
    }

    private static ProgressCommandResult Success(
        DecisionRequest request,
        string projectCode,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        Guid correlationId,
        string message) =>
        new()
        {
            CommandId = request.CommandId,
            CorrelationId = correlationId,
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            Message = message,
            ProjectCode = projectCode,
            TaskId = request.TaskId,
            PreviousState = execution.State,
            CurrentState = execution.State,
            PreviousPhase = execution.Phase,
            CurrentPhase = execution.Phase,
            PreviousVersion = execution.Version,
            CurrentVersion = execution.Version,
            PreviousProgress = task.Progress,
            CurrentProgress = task.Progress
        };

    private static ProgressCommandResult FromCurrent(
        DecisionRequest request,
        TaskProgressSnapshot task,
        TaskExecutionRecord execution,
        string code,
        string message,
        Guid correlationId,
        IReadOnlyList<ExecutionValidationIssue>? issues = null) =>
        new()
        {
            CommandId = request.CommandId,
            CorrelationId = correlationId,
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = task.ProjectCode,
            TaskId = request.TaskId,
            PreviousState = execution.State,
            CurrentState = execution.State,
            PreviousPhase = execution.Phase,
            CurrentPhase = execution.Phase,
            PreviousVersion = execution.Version,
            CurrentVersion = execution.Version,
            PreviousProgress = task.Progress,
            CurrentProgress = task.Progress,
            Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
        };

    private static ProgressCommandResult Failure(
        DecisionRequest request,
        string code,
        string message,
        string projectCode = "",
        Guid? correlationId = null) =>
        new()
        {
            CommandId = request.CommandId == Guid.Empty
                ? Guid.NewGuid()
                : request.CommandId,
            CorrelationId = correlationId ??
                (request.CorrelationId == Guid.Empty
                    ? request.CommandId
                    : request.CorrelationId),
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = projectCode,
            TaskId = request.TaskId
        };

    private sealed record DecisionRequest
    {
        public Guid CommandId { get; init; }
        public Guid CorrelationId { get; init; }
        public int TaskId { get; init; }
        public long ExpectedVersion { get; init; }
        public bool Approve { get; init; }
        public string ReasonCode { get; init; } = string.Empty;
        public string Comment { get; init; } = string.Empty;
        public string Source { get; init; } = string.Empty;
        public string CommandCode { get; init; } = string.Empty;
        public string RequestJson { get; init; } = string.Empty;
    }
}
