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
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Data;
using System.Text.Json;
using LifecycleDependencyParser = SmartHouse.Modules.Execution.Policies.LifecycleDependencyParser;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskReopenWorkflowService : ITaskReopenWorkflowService
{
    private const string TaskRightCode = "taskmanagement";
    private const string FlowTypeCode = "taskreopen";
    private const int MinimumTextLength = 5;
    private const int MaximumReasonLength = 2000;
    private const int MaximumImpactLength = 4000;

    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IDatabaseTransactionRunner _transactionRunner;
    private readonly ITaskReopenWorkflowRepository _workflowRepository;
    private readonly ITaskLifecycleRepository _lifecycleRepository;
    private readonly ITaskProgressRepository _progressRepository;
    private readonly ITaskRollupService _rollupService;
    private readonly ITaskResumePolicy _resumePolicy;
    private readonly IExecutionStateMachine _stateMachine;
    private readonly ICurrentUserService _currentUserService;
    private readonly IProjectContextService _projectContextService;
    private readonly IWorkflowService _workflowService;
    private readonly PermissionHelper _permissionHelper;
    private readonly ILogger<TaskReopenWorkflowService> _logger;

    public TaskReopenWorkflowService(
        IDatabaseTransactionRunner transactionRunner,
        ITaskReopenWorkflowRepository workflowRepository,
        ITaskLifecycleRepository lifecycleRepository,
        ITaskProgressRepository progressRepository,
        ITaskRollupService rollupService,
        ITaskResumePolicy resumePolicy,
        IExecutionStateMachine stateMachine,
        ICurrentUserService currentUserService,
        IProjectContextService projectContextService,
        IWorkflowService workflowService,
        PermissionHelper permissionHelper,
        ILogger<TaskReopenWorkflowService> logger)
    {
        _transactionRunner = transactionRunner
            ?? throw new ArgumentNullException(nameof(transactionRunner));
        _workflowRepository = workflowRepository
            ?? throw new ArgumentNullException(nameof(workflowRepository));
        _lifecycleRepository = lifecycleRepository
            ?? throw new ArgumentNullException(nameof(lifecycleRepository));
        _progressRepository = progressRepository
            ?? throw new ArgumentNullException(nameof(progressRepository));
        _rollupService = rollupService
            ?? throw new ArgumentNullException(nameof(rollupService));
        _resumePolicy = resumePolicy
            ?? throw new ArgumentNullException(nameof(resumePolicy));
        _stateMachine = stateMachine
            ?? throw new ArgumentNullException(nameof(stateMachine));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
        _projectContextService = projectContextService
            ?? throw new ArgumentNullException(nameof(projectContextService));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(nameof(permissionHelper));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<TaskReopenRequestResult> SubmitAsync(SubmitTaskReopenRequestCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var invalid = ValidateSubmission(command);
        if (invalid is not null)
            return invalid;

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        var projectContext = await _projectContextService.GetCurrentProjectAsync(
            cancellationToken);

        if (!projectContext.HasProject || projectContext.IsAllProjects)
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.ProjectRequired,
                "Select a specific project before submitting a reopen request.");
        }

        if (!await _permissionHelper.HasPermissionAsync(
                TaskRightCode,
                UserAccessRight.Edit,
                cancellationToken))
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.AccessDenied,
                "You do not have permission to submit task reopen requests.",
                projectContext.ProjectId);
        }

        var workflow = await _workflowService.GetActiveWorkflowAsync(
            FlowTypeCode);

        if (workflow is null ||
            string.IsNullOrWhiteSpace(workflow.WorkflowCode) ||
            string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.WorkflowNotConfigured,
                "An active task-reopen workflow with a level-one approver is required.",
                projectContext.ProjectId);
        }

        var resourceContactId = ResolveResourceContactId(
            currentUser.UserId);

        var correlationId = command.CorrelationId == Guid.Empty
            ? command.CommandId
            : command.CorrelationId;

        var requestNo = CreateRequestNumber(command.CommandId);
        var activeKey = $"{projectContext.ProjectId}:{command.TaskId}";

        try
        {
            return await _transactionRunner.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existingCommand =
                        await _lifecycleRepository.GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            token);

                    if (existingCommand is not null)
                    {
                        return ResolveExistingCommand(
                            command.CommandId,
                            command.TaskId,
                            projectContext.ProjectId,
                            existingCommand);
                    }

                    var insertedCommand =
                        await _lifecycleRepository.TryInsertCommandAsync(
                            connection,
                            transaction,
                            new TaskProgressCommandEnvelope
                            {
                                CommandId = command.CommandId,
                                CorrelationId = correlationId,
                                ProjectCode = projectContext.ProjectId,
                                TaskId = command.TaskId,
                                CommandCode =
                                    ExecutionCommandCodes
                                        .SubmitTaskReopenRequest,
                                ExpectedVersion = command.ExpectedVersion,
                                RequestedByUserId = currentUser.UserId,
                                RequestedAtUtc = DateTime.UtcNow,
                                Source = command.Source,
                                Comment = command.Reason,
                                RequestJson = JsonSerializer.Serialize(
                                    command,
                                    JsonOptions)
                            },
                            token);

                    if (!insertedCommand)
                    {
                        var concurrent =
                            await _lifecycleRepository
                                .GetCommandForUpdateAsync(
                                    connection,
                                    transaction,
                                    command.CommandId,
                                    token);

                        return concurrent is null
                            ? Fail(
                                command.TaskId,
                                ExecutionResultCodes.CommandInProgress,
                                "The reopen submission command is already being processed.",
                                projectContext.ProjectId)
                            : ResolveExistingCommand(
                                command.CommandId,
                                command.TaskId,
                                projectContext.ProjectId,
                                concurrent);
                    }

                    var task = await _lifecycleRepository.GetTaskForUpdateAsync(
                        connection,
                        transaction,
                        projectContext.ProjectId,
                        command.TaskId,
                        token);

                    if (task is null)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes.TaskNotFound,
                                "The task was not found.",
                                projectContext.ProjectId),
                            token);
                    }

                    if (await _lifecycleRepository.HasChildrenAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            command.TaskId,
                            token))
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes.ParentTaskProtected,
                                "A roll-up task cannot be reopened directly.",
                                projectContext.ProjectId),
                            token);
                    }

                    var execution = await _lifecycleRepository
                        .GetExecutionForUpdateAsync(
                            connection,
                            transaction,
                            projectContext.ProjectId,
                            command.TaskId,
                            token);

                    if (execution is null)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes.ExecutionStateMissing,
                                "The task execution state is missing.",
                                projectContext.ProjectId),
                            token);
                    }

                    if (execution.Version != command.ExpectedVersion)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes.ConcurrencyConflict,
                                $"The task changed after it was loaded. Expected version {command.ExpectedVersion}, current version {execution.Version}.",
                                projectContext.ProjectId),
                            token);
                    }

                    if (execution.State != TaskExecutionState.Completed ||
                        task.Progress < 100m)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes.InvalidState,
                                "Only a verified completed task can be submitted for reopening.",
                                projectContext.ProjectId),
                            token);
                    }

                    if (await _workflowRepository
                            .HasPendingRequestForTaskAsync(
                                connection,
                                transaction,
                                projectContext.ProjectId,
                                command.TaskId,
                                token))
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes
                                    .ReopenRequestAlreadyPending,
                                "A reopen request is already pending for this task.",
                                projectContext.ProjectId),
                            token);
                    }

                    var requestedAtUtc = DateTime.UtcNow;
                    var insertedRequest =
                        await _workflowRepository.TryInsertRequestAsync(
                            connection,
                            transaction,
                            new TaskReopenWorkflowRuntime
                            {
                                RequestNo = requestNo,
                                ProjectCode = projectContext.ProjectId,
                                TaskId = command.TaskId,
                                WorkflowCode = workflow.WorkflowCode,
                                CurrentRoleCode = workflow.FirstRoleCode,
                                RequestStatus = "Pending",
                                SubmittedVersion = execution.Version,
                                PreviousProgress = task.Progress,
                                TargetProgress = command.TargetProgress,
                                ReasonCode = command.ReasonCode.Trim(),
                                Reason = command.Reason.Trim(),
                                ImpactStatement =
                                    command.ImpactStatement.Trim(),
                                RequestedByUserId = currentUser.UserId,
                                RequestedAtUtc = requestedAtUtc
                            },
                            activeKey,
                            token);

                    if (!insertedRequest)
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.CommandId,
                            Fail(
                                command.TaskId,
                                ExecutionResultCodes
                                    .ReopenRequestAlreadyPending,
                                "A reopen request is already pending for this task.",
                                projectContext.ProjectId),
                            token);
                    }

                    await _workflowRepository.InsertPendingApprovalAsync(
                        connection,
                        transaction,
                        requestNo,
                        workflow.FirstRoleCode,
                        workflow.WorkflowCode,
                        currentUser.UserId,
                        resourceContactId,
                        token);

                    await _workflowRepository.InsertWorkflowTrailAsync(
                        connection,
                        transaction,
                        requestNo,
                        currentUser.UserId,
                        workflow.WorkflowCode,
                        currentUser.AppCode,
                        action: "0",
                        level: 0,
                        roleName: "Submitted",
                        rolecode: string.Empty,
                        comment: command.Reason.Trim(),
                        cancellationToken: token);

                    var eventId = Guid.NewGuid();
                    var payload = JsonSerializer.Serialize(
                        new
                        {
                            EventId = eventId,
                            CommandId = command.CommandId,
                            CorrelationId = correlationId,
                            RequestNo = requestNo,
                            ProjectCode = projectContext.ProjectId,
                            command.TaskId,
                            TaskName = task.Name,
                            PreviousProgress = task.Progress,
                            command.TargetProgress,
                            command.ReasonCode,
                            command.Reason,
                            command.ImpactStatement,
                            WorkflowCode = workflow.WorkflowCode,
                            CurrentRoleCode = workflow.FirstRoleCode,
                            RequestedByUserId = currentUser.UserId,
                            RequestedAtUtc = requestedAtUtc
                        },
                        JsonOptions);

                    await _lifecycleRepository.InsertOutboxAsync(
                        connection,
                        transaction,
                        eventId,
                        command.CommandId,
                        correlationId,
                        projectContext.ProjectId,
                        command.TaskId,
                        ExecutionEventTypes.TaskReopenRequested,
                        payload,
                        requestedAtUtc,
                        token);

                    var result = new TaskReopenRequestResult
                    {
                        Succeeded = true,
                        Code = ExecutionResultCodes.Succeeded,
                        Message =
                            $"Task reopen request {requestNo} was submitted for approval.",
                        RequestNo = requestNo,
                        ProjectCode = projectContext.ProjectId,
                        TaskId = command.TaskId,
                        Status = "Pending",
                        CurrentRoleCode = workflow.FirstRoleCode,
                        TaskWasReopened = false,
                        CurrentExecutionVersion = execution.Version
                    };

                    await CompleteCommandAsync(
                        connection,
                        transaction,
                        command.CommandId,
                        "Completed",
                        result,
                        requestedAtUtc,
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
                "Task reopen submission failed. CommandId: {CommandId}, TaskId: {TaskId}",
                command.CommandId,
                command.TaskId);

            return Fail(
                command.TaskId,
                ExecutionResultCodes.UnexpectedFailure,
                "The reopen request could not be submitted. No partial workflow data was committed.",
                projectContext.ProjectId);
        }
    }

    public async Task<TaskReopenRequestResult> DecideAsync(
        TaskReopenDecisionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var invalid = ValidateDecision(command);
        if (invalid is not null)
            return invalid;

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
        {
            return Fail(
                0,
                ExecutionResultCodes.NotAuthenticated,
                "The current user is not authenticated.");
        }

        if (!await _permissionHelper.HasPermissionAsync(
                TaskRightCode,
                UserAccessRight.Approve,
                cancellationToken))
        {
            return Fail(
                0,
                ExecutionResultCodes.AccessDenied,
                "You do not have permission to approve task reopen requests.");
        }

        string roleCode;
        try
        {
            roleCode = await _workflowService
                .GetCurrentUserWorkflowRoleCodeAsync();
        }
        catch (Exception ex)
        {
            _logger.LogWarning(
                ex,
                "Task reopen decision denied because the user has no workflow role.");

            return Fail(
                0,
                ExecutionResultCodes.NotCurrentWorkflowApprover,
                "You are not assigned a workflow approval role.");
        }

        var correlationId = command.CorrelationId == Guid.Empty
            ? command.DecisionId
            : command.CorrelationId;

        try
        {
            return await _transactionRunner.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    var existingDecision =
                        await _lifecycleRepository.GetCommandForUpdateAsync(
                            connection,
                            transaction,
                            command.DecisionId,
                            token);

                    if (existingDecision is not null)
                    {
                        return ResolveExistingCommand(
                            command.DecisionId,
                            0,
                            string.Empty,
                            existingDecision);
                    }

                    var request = await _workflowRepository
                        .GetRequestForUpdateAsync(
                            connection,
                            transaction,
                            command.RequestNo.Trim(),
                            token);

                    if (request is null)
                    {
                        return Fail(
                            0,
                            ExecutionResultCodes.ReopenRequestNotFound,
                            "The task reopen request was not found.");
                    }

                    var commandCode = command.Approve
                        ? ExecutionCommandCodes.ApproveTaskReopen
                        : ExecutionCommandCodes.RejectTaskReopen;

                    var insertedDecision =
                        await _lifecycleRepository.TryInsertCommandAsync(
                            connection,
                            transaction,
                            new TaskProgressCommandEnvelope
                            {
                                CommandId = command.DecisionId,
                                CorrelationId = correlationId,
                                ProjectCode = request.ProjectCode,
                                TaskId = request.TaskId,
                                CommandCode = commandCode,
                                ExpectedVersion = request.SubmittedVersion,
                                RequestedByUserId = currentUser.UserId,
                                RequestedAtUtc = DateTime.UtcNow,
                                Source = command.Source,
                                Comment = command.Comment,
                                RequestJson = JsonSerializer.Serialize(
                                    command,
                                    JsonOptions)
                            },
                            token);

                    if (!insertedDecision)
                    {
                        var concurrent =
                            await _lifecycleRepository
                                .GetCommandForUpdateAsync(
                                    connection,
                                    transaction,
                                    command.DecisionId,
                                    token);

                        return concurrent is null
                            ? Fail(
                                request.TaskId,
                                ExecutionResultCodes.CommandInProgress,
                                "The workflow decision is already being processed.",
                                request.ProjectCode)
                            : ResolveExistingCommand(
                                command.DecisionId,
                                request.TaskId,
                                request.ProjectCode,
                                concurrent);
                    }

                    if (!string.Equals(
                            request.RequestStatus,
                            "Pending",
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.DecisionId,
                            Fail(
                                request.TaskId,
                                ExecutionResultCodes.ReopenRequestNotPending,
                                $"The request is already {request.RequestStatus}.",
                                request.ProjectCode),
                            token);
                    }

                    if (!string.Equals(
                            request.PendingRoleCode,
                            roleCode,
                            StringComparison.OrdinalIgnoreCase) ||
                        !string.Equals(
                            request.CurrentRoleCode,
                            roleCode,
                            StringComparison.OrdinalIgnoreCase))
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.DecisionId,
                            Fail(
                                request.TaskId,
                                ExecutionResultCodes
                                    .NotCurrentWorkflowApprover,
                                "You are not the current workflow approver for this request.",
                                request.ProjectCode),
                            token);
                    }

                    if (!await _workflowService.WorkflowContainsRoleAsync(
                            request.WorkflowCode,
                            roleCode))
                    {
                        return await RejectCommandAsync(
                            connection,
                            transaction,
                            command.DecisionId,
                            Fail(
                                request.TaskId,
                                ExecutionResultCodes
                                    .NotCurrentWorkflowApprover,
                                "Your role is not part of the configured reopen workflow.",
                                request.ProjectCode),
                            token);
                    }

                    var currentLevel =
                        await _workflowService.GetRoleLevelAsync(
                            request.WorkflowCode,
                            roleCode);

                    var nextRole = command.Approve
                        ? await _workflowService.GetNextRoleAsync(
                            request.WorkflowCode,
                            roleCode)
                        : null;

                    var occurredAtUtc = DateTime.UtcNow;
                    var resourceContactId = ResolveResourceContactId(
                        request.ResourceContactId,
                        request.RequestedByUserId,
                        currentUser.UserId);

                    if (!command.Approve)
                    {
                        return await RejectRequestAsync(
                            connection,
                            transaction,
                            command,
                            correlationId,
                            request,
                            currentUser.UserId,
                            currentUser.AppCode,
                            roleCode,
                            currentLevel,
                            resourceContactId,
                            occurredAtUtc,
                            token);
                    }

                    if (!string.IsNullOrWhiteSpace(nextRole))
                    {
                        return await AdvanceApprovalAsync(
                            connection,
                            transaction,
                            command,
                            correlationId,
                            request,
                            currentUser.UserId,
                            currentUser.AppCode,
                            roleCode,
                            currentLevel,
                            nextRole,
                            resourceContactId,
                            occurredAtUtc,
                            token);
                    }

                    return await FinalizeApprovedReopenAsync(
                        connection,
                        transaction,
                        command,
                        correlationId,
                        request,
                        currentUser.UserId,
                        currentUser.AppCode,
                        roleCode,
                        currentLevel,
                        resourceContactId,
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
                "Task reopen decision failed. DecisionId: {DecisionId}, RequestNo: {RequestNo}",
                command.DecisionId,
                command.RequestNo);

            return Fail(
                0,
                ExecutionResultCodes.UnexpectedFailure,
                "The workflow decision failed. No partial approval or task update was committed.");
        }
    }

    private async Task<TaskReopenRequestResult> RejectRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskReopenDecisionCommand command,
        Guid correlationId,
        TaskReopenWorkflowRuntime request,
        string userId,
        string appCode,
        string roleCode,
        int currentLevel,
        string resourceContactId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var updated = await _workflowRepository.FinalizeRequestAsync(
            connection,
            transaction,
            request.RequestNo,
            request.RowVersion,
            "Rejected",
            currentLevel,
            userId,
            roleCode,
            command.Comment.Trim(),
            occurredAtUtc,
            cancellationToken);

        if (updated != 1)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                command.DecisionId,
                Fail(
                    request.TaskId,
                    ExecutionResultCodes.ConcurrencyConflict,
                    "The reopen request changed while the rejection was being processed.",
                    request.ProjectCode),
                cancellationToken);
        }

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            request.RequestNo,
            roleCode,
            null,
            request.WorkflowCode,
            request.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            request.RequestNo,
            userId,
            request.WorkflowCode,
            appCode,
            action: "2",
            level: currentLevel,
            roleName: roleCode,
            rolecode: roleCode,
            comment: command.Comment.Trim(),
            cancellationToken: cancellationToken);

        var eventId = Guid.NewGuid();

        await _lifecycleRepository.InsertOutboxAsync(
            connection,
            transaction,
            eventId,
            command.DecisionId,
            correlationId,
            request.ProjectCode,
            request.TaskId,
            ExecutionEventTypes.TaskReopenRejected,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    command.DecisionId,
                    request.RequestNo,
                    request.ProjectCode,
                    request.TaskId,
                    RejectedByUserId = userId,
                    RoleCode = roleCode,
                    Comment = command.Comment.Trim(),
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        var result = Success(
            request,
            "Rejected",
            $"Reopen request {request.RequestNo} was rejected.",
            reopened: false,
            request.SubmittedVersion);

        await CompleteCommandAsync(
            connection,
            transaction,
            command.DecisionId,
            "Completed",
            result,
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<TaskReopenRequestResult> AdvanceApprovalAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskReopenDecisionCommand command,
        Guid correlationId,
        TaskReopenWorkflowRuntime request,
        string userId,
        string appCode,
        string roleCode,
        int currentLevel,
        string nextRole,
        string resourceContactId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var advanced = await _workflowRepository.AdvanceRequestAsync(
            connection,
            transaction,
            request.RequestNo,
            request.RowVersion,
            nextRole,
            currentLevel,
            userId,
            roleCode,
            command.Comment.Trim(),
            occurredAtUtc,
            cancellationToken);

        if (advanced != 1)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                command.DecisionId,
                Fail(
                    request.TaskId,
                    ExecutionResultCodes.ConcurrencyConflict,
                    "The reopen request changed while the approval was being processed.",
                    request.ProjectCode),
                cancellationToken);
        }

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            request.RequestNo,
            roleCode,
            nextRole,
            request.WorkflowCode,
            request.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            request.RequestNo,
            userId,
            request.WorkflowCode,
            appCode,
            action: "1",
            level: currentLevel,
            roleName: roleCode,
            rolecode: roleCode,
            comment: command.Comment.Trim(),
            cancellationToken: cancellationToken);

        var eventId = Guid.NewGuid();

        await _lifecycleRepository.InsertOutboxAsync(
            connection,
            transaction,
            eventId,
            command.DecisionId,
            correlationId,
            request.ProjectCode,
            request.TaskId,
            ExecutionEventTypes.TaskReopenApprovalAdvanced,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    command.DecisionId,
                    request.RequestNo,
                    request.ProjectCode,
                    request.TaskId,
                    ApprovedLevel = currentLevel,
                    ApprovedRoleCode = roleCode,
                    NextRoleCode = nextRole,
                    ApprovedByUserId = userId,
                    Comment = command.Comment.Trim(),
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        var result = new TaskReopenRequestResult
        {
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            Message =
                $"Request {request.RequestNo} was approved at level {currentLevel} and moved to {nextRole}.",
            RequestNo = request.RequestNo,
            ProjectCode = request.ProjectCode,
            TaskId = request.TaskId,
            Status = "Pending",
            CurrentRoleCode = nextRole,
            TaskWasReopened = false,
            CurrentExecutionVersion = request.SubmittedVersion
        };

        await CompleteCommandAsync(
            connection,
            transaction,
            command.DecisionId,
            "Completed",
            result,
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<TaskReopenRequestResult> FinalizeApprovedReopenAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskReopenDecisionCommand command,
        Guid correlationId,
        TaskReopenWorkflowRuntime request,
        string userId,
        string appCode,
        string roleCode,
        int currentLevel,
        string resourceContactId,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken)
    {
        var task = await _lifecycleRepository.GetTaskForUpdateAsync(
            connection,
            transaction,
            request.ProjectCode,
            request.TaskId,
            cancellationToken);

        var execution = await _lifecycleRepository.GetExecutionForUpdateAsync(
            connection,
            transaction,
            request.ProjectCode,
            request.TaskId,
            cancellationToken);

        if (task is null || execution is null)
        {
            return await SupersedeRequestAsync(
                connection,
                transaction,
                command,
                correlationId,
                request,
                userId,
                appCode,
                roleCode,
                currentLevel,
                resourceContactId,
                occurredAtUtc,
                ExecutionResultCodes.TaskNotFound,
                "The completed task or its execution state no longer exists. The reopen request was superseded.",
                cancellationToken);
        }

        if (await _lifecycleRepository.HasChildrenAsync(
                connection,
                transaction,
                request.ProjectCode,
                request.TaskId,
                cancellationToken))
        {
            return await SupersedeRequestAsync(
                connection,
                transaction,
                command,
                correlationId,
                request,
                userId,
                appCode,
                roleCode,
                currentLevel,
                resourceContactId,
                occurredAtUtc,
                ExecutionResultCodes.ParentTaskProtected,
                "The task became a roll-up task after submission. The reopen request was superseded.",
                cancellationToken);
        }

        if (execution.Version != request.SubmittedVersion)
        {
            return await SupersedeRequestAsync(
                connection,
                transaction,
                command,
                correlationId,
                request,
                userId,
                appCode,
                roleCode,
                currentLevel,
                resourceContactId,
                occurredAtUtc,
                ExecutionResultCodes.ConcurrencyConflict,
                $"The task changed after submission. Submitted version {request.SubmittedVersion}, current version {execution.Version}. The reopen request was superseded.",
                cancellationToken);
        }

        if (task.Progress < 100m)
        {
            return await SupersedeRequestAsync(
                connection,
                transaction,
                command,
                correlationId,
                request,
                userId,
                appCode,
                roleCode,
                currentLevel,
                resourceContactId,
                occurredAtUtc,
                ExecutionResultCodes.InvalidState,
                "The task is no longer recorded at 100% progress. The reopen request was superseded.",
                cancellationToken);
        }

        if (!_stateMachine.TryApproveReopen(
                execution.State,
                out var targetState,
                out var targetPhase,
                out var transitionMessage))
        {
            return await SupersedeRequestAsync(
                connection,
                transaction,
                command,
                correlationId,
                request,
                userId,
                appCode,
                roleCode,
                currentLevel,
                resourceContactId,
                occurredAtUtc,
                ExecutionResultCodes.InvalidState,
                $"{transitionMessage ?? "The task cannot be reopened from its current state."} The reopen request was superseded.",
                cancellationToken);
        }

        var readinessIssues = await EvaluateReopenReadinessAsync(
            connection,
            transaction,
            task,
            cancellationToken);

        if (readinessIssues.Count > 0)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                command.DecisionId,
                Fail(
                    request.TaskId,
                    ExecutionResultCodes.ReadinessFailed,
                    "The task cannot be reopened until its current execution-readiness issues are resolved.",
                    request.ProjectCode,
                    readinessIssues),
                cancellationToken);
        }

        var taskRows = await _progressRepository.UpdateTaskAsync(
            connection,
            transaction,
            request.ProjectCode,
            request.TaskId,
            request.TargetProgress,
            task.Work,
            task.Notes,
            "In Progress",
            cancellationToken);

        if (taskRows != 1)
        {
            throw new InvalidOperationException(
                "The task could not be reopened.");
        }

        var lifecycleMetadata = JsonSerializer.Serialize(
            new
            {
                request.RequestNo,
                request.ReasonCode,
                request.Reason,
                request.ImpactStatement,
                request.PreviousProgress,
                request.TargetProgress,
                ApprovedAtLevel = currentLevel,
                ApprovedByRole = roleCode
            },
            JsonOptions);

        var stateRows =
            await _lifecycleRepository.UpdateLifecycleStateAsync(
                connection,
                transaction,
                request.ProjectCode,
                request.TaskId,
                execution.Version,
                targetState,
                targetPhase,
                previousOperationalState: TaskExecutionState.Completed,
                reasonCode: request.ReasonCode,
                reason: request.Reason,
                ownerUserId: userId,
                expectedResolutionAtUtc: null,
                verificationStatus: "Reopened",
                blockReasonCode: null,
                blockReason: null,
                pausedAtUtc: null,
                blockedAtUtc: null,
                cancelledAtUtc: null,
                reopenedAtUtc: occurredAtUtc,
                lifecycleMetadataJson: lifecycleMetadata,
                commandId: command.DecisionId,
                commandCode: ExecutionCommandCodes.ApproveTaskReopen,
                userId: userId,
                changedAtUtc: occurredAtUtc,
                cancellationToken: cancellationToken);

        if (stateRows != 1)
        {
            throw new InvalidOperationException(
                "The task execution state changed concurrently.");
        }

        var newVersion = execution.Version + 1;
        var eventId = Guid.NewGuid();

        await _lifecycleRepository.InsertHistoryAsync(
            connection,
            transaction,
            eventId,
            command.DecisionId,
            correlationId,
            task,
            ExecutionCommandCodes.ApproveTaskReopen,
            execution,
            targetState,
            targetPhase,
            request.TargetProgress,
            newVersion,
            userId,
            occurredAtUtc,
            command.Source,
            command.Comment.Trim(),
            lifecycleMetadata,
            cancellationToken);

        var rollup = await _rollupService.RecalculateAsync(
            connection,
            transaction,
            request.ProjectCode,
            request.TaskId,
            command.DecisionId,
            correlationId,
            userId,
            command.Source,
            occurredAtUtc,
            cancellationToken);

        var updatedTask = await _progressRepository.GetTaskForUpdateAsync(
            connection,
            transaction,
            request.ProjectCode,
            request.TaskId,
            cancellationToken)
            ?? throw new InvalidOperationException(
                "The reopened task could not be reloaded.");

        await _progressRepository.InsertProgressTimestampAsync(
            connection,
            transaction,
            updatedTask,
            request.TargetProgress,
            task.Work,
            "In Progress",
            rollup.Project.CurrentProgress,
            occurredAtUtc,
            cancellationToken);

        var finalized = await _workflowRepository.FinalizeRequestAsync(
            connection,
            transaction,
            request.RequestNo,
            request.RowVersion,
            "Approved",
            currentLevel,
            userId,
            roleCode,
            command.Comment.Trim(),
            occurredAtUtc,
            cancellationToken);

        if (finalized != 1)
        {
            throw new InvalidOperationException(
                "The reopen request changed concurrently.");
        }

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            request.RequestNo,
            roleCode,
            null,
            request.WorkflowCode,
            request.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            request.RequestNo,
            userId,
            request.WorkflowCode,
            appCode,
            action: "1",
            level: currentLevel,
            roleName: roleCode,
            rolecode: roleCode,
            comment: command.Comment.Trim(),
            cancellationToken: cancellationToken);

        var result = Success(
            request,
            "Approved",
            $"Task {request.TaskId} was reopened after final workflow approval.",
            reopened: true,
            newVersion);

        await _lifecycleRepository.InsertOutboxAsync(
            connection,
            transaction,
            eventId,
            command.DecisionId,
            correlationId,
            request.ProjectCode,
            request.TaskId,
            ExecutionEventTypes.TaskReopened,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    command.DecisionId,
                    request.RequestNo,
                    request.ProjectCode,
                    request.TaskId,
                    PreviousState = execution.State.ToString(),
                    NewState = targetState.ToString(),
                    PreviousProgress = task.Progress,
                    NewProgress = request.TargetProgress,
                    PreviousVersion = execution.Version,
                    NewVersion = newVersion,
                    ProjectProgress = rollup.Project,
                    ParentRollups = rollup.Parents,
                    ReopenedByUserId = userId,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        await CompleteCommandAsync(
            connection,
            transaction,
            command.DecisionId,
            "Completed",
            result,
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<TaskReopenRequestResult> SupersedeRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskReopenDecisionCommand command,
        Guid correlationId,
        TaskReopenWorkflowRuntime request,
        string userId,
        string appCode,
        string roleCode,
        int currentLevel,
        string resourceContactId,
        DateTime occurredAtUtc,
        string resultCode,
        string message,
        CancellationToken cancellationToken)
    {
        var finalized = await _workflowRepository.FinalizeRequestAsync(
            connection,
            transaction,
            request.RequestNo,
            request.RowVersion,
            "Superseded",
            currentLevel,
            userId,
            roleCode,
            message,
            occurredAtUtc,
            cancellationToken);

        if (finalized != 1)
        {
            return await RejectCommandAsync(
                connection,
                transaction,
                command.DecisionId,
                Fail(
                    request.TaskId,
                    ExecutionResultCodes.ConcurrencyConflict,
                    "The reopen request changed while it was being superseded.",
                    request.ProjectCode),
                cancellationToken);
        }

        await _workflowRepository.MovePendingApprovalAsync(
            connection,
            transaction,
            request.RequestNo,
            roleCode,
            null,
            request.WorkflowCode,
            request.RequestedByUserId,
            resourceContactId,
            cancellationToken);

        await _workflowRepository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            request.RequestNo,
            userId,
            request.WorkflowCode,
            appCode,
            action: "3",
            level: currentLevel,
            roleName: roleCode,
            rolecode: roleCode,
            comment: message,
            cancellationToken: cancellationToken);

        var eventId = Guid.NewGuid();

        await _lifecycleRepository.InsertOutboxAsync(
            connection,
            transaction,
            eventId,
            command.DecisionId,
            correlationId,
            request.ProjectCode,
            request.TaskId,
            ExecutionEventTypes.TaskReopenSuperseded,
            JsonSerializer.Serialize(
                new
                {
                    EventId = eventId,
                    command.DecisionId,
                    request.RequestNo,
                    request.ProjectCode,
                    request.TaskId,
                    ResultCode = resultCode,
                    Reason = message,
                    SupersededByUserId = userId,
                    RoleCode = roleCode,
                    OccurredAtUtc = occurredAtUtc
                },
                JsonOptions),
            occurredAtUtc,
            cancellationToken);

        var result = new TaskReopenRequestResult
        {
            Succeeded = false,
            Code = resultCode,
            Message = message,
            RequestNo = request.RequestNo,
            ProjectCode = request.ProjectCode,
            TaskId = request.TaskId,
            Status = "Superseded",
            CurrentRoleCode = null,
            TaskWasReopened = false,
            CurrentExecutionVersion = request.SubmittedVersion
        };

        await CompleteCommandAsync(
            connection,
            transaction,
            command.DecisionId,
            "Rejected",
            result,
            occurredAtUtc,
            cancellationToken);

        return result;
    }

    private async Task<IReadOnlyList<ExecutionValidationIssue>>
        EvaluateReopenReadinessAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            TaskLifecycleTaskSnapshot task,
            CancellationToken cancellationToken)
    {
        var assignments = await _progressRepository
            .GetAssignmentsForUpdateAsync(
                connection,
                transaction,
                task.ProjectCode,
                task.TaskId,
                cancellationToken);

        var parsed = LifecycleDependencyParser.Parse(task.Predecessor);
        var issues = new List<ExecutionValidationIssue>();

        foreach (var invalidToken in parsed.InvalidTokens)
        {
            issues.Add(new ExecutionValidationIssue
            {
                Code = "REOPEN.DEPENDENCY_FORMAT_INVALID",
                Dimension = "Dependencies",
                Message =
                    $"Invalid predecessor definition: {invalidToken}.",
                IsBlocking = true
            });
        }

        var predecessorIds = parsed.Dependencies
            .Select(item => item.TaskId)
            .Distinct()
            .ToArray();

        var predecessors = await _progressRepository
            .GetPredecessorsForUpdateAsync(
                connection,
                transaction,
                task.ProjectCode,
                predecessorIds,
                cancellationToken);

        issues.AddRange(_resumePolicy.Evaluate(
            task,
            assignments,
            parsed.Dependencies,
            predecessors));

        return issues;
    }

    private async Task<TaskReopenRequestResult> RejectCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        TaskReopenRequestResult result,
        CancellationToken cancellationToken)
    {
        await CompleteCommandAsync(
            connection,
            transaction,
            commandId,
            "Rejected",
            result,
            DateTime.UtcNow,
            cancellationToken);

        return result;
    }

    private Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        string commandStatus,
        TaskReopenRequestResult result,
        DateTime completedAtUtc,
        CancellationToken cancellationToken)
    {
        return _lifecycleRepository.CompleteCommandAsync(
            connection,
            transaction,
            commandId,
            commandStatus,
            result.Code,
            result.Message,
            JsonSerializer.Serialize(result, JsonOptions),
            completedAtUtc,
            cancellationToken);
    }

    private static TaskReopenRequestResult? ValidateSubmission(SubmitTaskReopenRequestCommand command)
    {
        if (command.CommandId == Guid.Empty ||
            command.TaskId <= 0 ||
            command.ExpectedVersion <= 0 ||
            command.TargetProgress is < 0m or >= 100m)
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.InvalidCommand,
                "A valid command ID, task, execution version and target progress below 100% are required.");
        }

        if (string.IsNullOrWhiteSpace(command.Source))
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.InvalidCommand,
                "Command source is required.");
        }

        if (!TaskLifecycleReasonCodes.Reopen.All.Contains(
                command.ReasonCode))
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.ReasonRequired,
                "Select a valid task-reopen reason.");
        }

        var reason = command.Reason.Trim();
        var impact = command.ImpactStatement.Trim();

        if (reason.Length < MinimumTextLength ||
            impact.Length < MinimumTextLength)
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.CommentRequired,
                "Provide a detailed reopen reason and impact statement.");
        }

        if (reason.Length > MaximumReasonLength ||
            impact.Length > MaximumImpactLength)
        {
            return Fail(
                command.TaskId,
                ExecutionResultCodes.CommentRequired,
                "The reopen reason or impact statement exceeds the supported length.");
        }

        return null;
    }

    private static TaskReopenRequestResult? ValidateDecision(
        TaskReopenDecisionCommand command)
    {
        if (command.DecisionId == Guid.Empty ||
            string.IsNullOrWhiteSpace(command.RequestNo))
        {
            return Fail(
                0,
                ExecutionResultCodes.InvalidCommand,
                "A request number and decision ID are required.");
        }

        if (string.IsNullOrWhiteSpace(command.Source))
        {
            return Fail(
                0,
                ExecutionResultCodes.InvalidCommand,
                "Decision source is required.");
        }

        var comment = command.Comment.Trim();

        if (comment.Length < MinimumTextLength ||
            comment.Length > MaximumReasonLength)
        {
            return Fail(
                0,
                ExecutionResultCodes.DecisionCommentRequired,
                $"Provide a decision comment between {MinimumTextLength} and {MaximumReasonLength:N0} characters.");
        }

        return null;
    }

    private static TaskReopenRequestResult ResolveExistingCommand(
        Guid commandId,
        int taskId,
        string projectCode,
        TaskProgressCommandJournalRecord existing)
    {
        if (!string.IsNullOrWhiteSpace(existing.ResultJson))
        {
            try
            {
                var parsed =
                    JsonSerializer.Deserialize<TaskReopenRequestResult>(
                        existing.ResultJson,
                        JsonOptions);

                if (parsed is not null)
                    return parsed;
            }
            catch (JsonException)
            {
            }
        }

        return Fail(
            taskId,
            ExecutionResultCodes.CommandInProgress,
            $"Command {commandId} already exists with status '{existing.CommandStatus}'.",
            projectCode);
    }

    private static TaskReopenRequestResult Success(
        TaskReopenWorkflowRuntime request,
        string status,
        string message,
        bool reopened,
        long version) =>
        new()
        {
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            Message = message,
            RequestNo = request.RequestNo,
            ProjectCode = request.ProjectCode,
            TaskId = request.TaskId,
            Status = status,
            CurrentRoleCode = status == "Pending"
                ? request.CurrentRoleCode
                : null,
            TaskWasReopened = reopened,
            CurrentExecutionVersion = version
        };

    private static TaskReopenRequestResult Fail(
        int taskId,
        string code,
        string message,
        string projectCode = "",
        IReadOnlyList<ExecutionValidationIssue>? issues = null) =>
        new()
        {
            Succeeded = false,
            Code = code,
            Message = message,
            ProjectCode = projectCode,
            TaskId = taskId,
            Status = "Failed",
            Issues = issues ?? Array.Empty<ExecutionValidationIssue>()
        };

    private static string ResolveResourceContactId(params string?[] candidates)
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

    private static string CreateRequestNumber(Guid commandId) =>
        $"TRW-{commandId:N}";
}
