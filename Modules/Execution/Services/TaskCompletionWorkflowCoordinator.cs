using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Workflow.Interface;
using System.Data;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskCompletionWorkflowCoordinator
    : ITaskCompletionWorkflowCoordinator
{
    private readonly ITaskCompletionWorkflowRepository _repository;
    private readonly IWorkflowService _workflowService;

    public TaskCompletionWorkflowCoordinator(
        ITaskCompletionWorkflowRepository repository,
        IWorkflowService workflowService)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
    }

    public async Task<TaskCompletionWorkflowRoute> ResolveRouteAsync(
        string requestedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            requestedByUserId);

        var requesterContactId = requestedByUserId.Trim();
        if (requesterContactId.Length > 50)
        {
            return new TaskCompletionWorkflowRoute
            {
                Succeeded = false,
                Code = ExecutionResultCodes.InvalidCommand,
                Message =
                    "The current user/contact identity exceeds " +
                    "50 characters."
            };
        }

        var workflow = await _workflowService.GetActiveWorkflowAsync(
            TaskCompletionWorkflowCodes.FlowType);

        if (workflow is null ||
            string.IsNullOrWhiteSpace(workflow.WorkflowCode) ||
            string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
        {
            return new TaskCompletionWorkflowRoute
            {
                Succeeded = false,
                Code = ExecutionResultCodes.WorkflowNotConfigured,
                Message =
                    "An active task-completion workflow with " +
                    "a level-one approver is required."
            };
        }

        return new TaskCompletionWorkflowRoute
        {
            Succeeded = true,
            Code = ExecutionResultCodes.Succeeded,
            WorkflowCode = workflow.WorkflowCode.Trim(),
            FirstRoleCode = workflow.FirstRoleCode.Trim(),
            RequesterContactId = requesterContactId
        };
    }

    public async Task<TaskCompletionWorkflowRuntime>
        CreateRequestAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            TaskCompletionWorkflowRoute route,
            string projectCode,
            int taskId,
            Guid submissionCommandId,
            long submittedVersion,
            decimal previousProgress,
            decimal submittedWork,
            string submissionComment,
            string requestedByUserId,
            string appCode,
            DateTime requestedAtUtc,
            CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(route);

        if (!route.Succeeded ||
            string.IsNullOrWhiteSpace(route.WorkflowCode) ||
            string.IsNullOrWhiteSpace(route.FirstRoleCode) ||
            string.IsNullOrWhiteSpace(route.RequesterContactId))
        {
            throw new InvalidOperationException(
                "The completion-workflow route is invalid.");
        }

        if (previousProgress is < 0m or >= 100m)
        {
            throw new InvalidOperationException(
                "The pre-submission progress must be below 100%.");
        }

        var requestNo =
            $"TCV-{submissionCommandId:N}";
        var activeKey = $"{projectCode.Trim()}:{taskId}";

        var request = new TaskCompletionWorkflowRuntime
        {
            RequestNo = requestNo,
            ProjectCode = projectCode.Trim(),
            TaskId = taskId,
            SubmissionCommandId = submissionCommandId,
            WorkflowCode = route.WorkflowCode,
            CurrentRoleCode = route.FirstRoleCode,
            RequestStatus = "Pending",
            SubmittedVersion = submittedVersion,
            PreviousProgress = decimal.Round(
                previousProgress,
                4,
                MidpointRounding.AwayFromZero),
            SubmittedProgress = 100m,
            SubmittedWork = decimal.Round(
                submittedWork,
                4,
                MidpointRounding.AwayFromZero),
            SubmissionComment = submissionComment.Trim(),
            RequestedByUserId = requestedByUserId.Trim(),
            RequestedAtUtc = requestedAtUtc,
            ApprovalLevel = 0,
            RowVersion = 1,
            ResourceContactId = route.RequesterContactId,
            PendingRoleCode = route.FirstRoleCode,
            PendingWorkflowCode = route.WorkflowCode,
            PendingSenderCode = requestedByUserId.Trim()
        };

        var inserted = await _repository.TryInsertRequestAsync(
            connection,
            transaction,
            request,
            activeKey,
            cancellationToken);

        if (!inserted)
        {
            throw new InvalidOperationException(
                "A completion approval request already exists " +
                "for this task or submission command.");
        }

        await _repository.InsertPendingApprovalAsync(
            connection,
            transaction,
            requestNo,
            route.FirstRoleCode,
            route.WorkflowCode,
            requestedByUserId,
            route.RequesterContactId,
            cancellationToken);

        await _repository.InsertWorkflowTrailAsync(
            connection,
            transaction,
            requestNo,
            route.RequesterContactId,
            route.WorkflowCode,
            appCode,
            action: "0",
            level: 0,
            roleName: "Submitted",
            roleCode: string.Empty,
            comment: submissionComment,
            cancellationToken: cancellationToken);

        return request;
    }
}
