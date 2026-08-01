using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ModelGovernanceWorkflowService
    : IModelGovernanceWorkflowService
{
    private readonly IModelGovernanceWorkflowRepository _repository;
    private readonly IWorkflowService _workflowService;
    private readonly IExecutionIntelligenceAccessEvaluator _access;
    private readonly ICurrentExecutionActor _actor;
    private readonly ICurrentUserService _currentUserService;

    public ModelGovernanceWorkflowService(
        IModelGovernanceWorkflowRepository repository,
        IWorkflowService workflowService,
        IExecutionIntelligenceAccessEvaluator access,
        ICurrentExecutionActor actor,
        ICurrentUserService currentUserService)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
        _actor = actor
            ?? throw new ArgumentNullException(nameof(actor));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
    }

    public async Task<ModelGovernanceWorkflowPreview> GetWorkflowPreviewAsync(
        CancellationToken cancellationToken = default)
    {
        var workflow = await _workflowService.GetActiveWorkflowAsync(
            ModelGovernanceWorkflowCodes.FlowTypeCode);

        if (workflow is null)
            return new ModelGovernanceWorkflowPreview();

        return new ModelGovernanceWorkflowPreview
        {
            WorkflowCode = workflow.WorkflowCode,
            WorkflowName = workflow.WorkflowName,
            RoleCodes = workflow.RoleLevels
                .Where(role => !string.IsNullOrWhiteSpace(role))
                .Select(role => role.Trim())
                .ToArray()
        };
    }

    public async Task<ModelApprovalCommandResult> SubmitAsync(
        ModelApprovalSubmissionCommand command,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);

        var actor = await _actor.GetAsync(cancellationToken);
        await _access.DemandAdminAsync(actor.DatabaseCode, cancellationToken);

        var currentUser = await GetCurrentUserAsync(cancellationToken);
        var workflow = await GetWorkflowPreviewAsync(cancellationToken);

        if (!workflow.IsConfigured)
        {
            return new ModelApprovalCommandResult(
                false,
                "WorkflowNotConfigured",
                "No active model governance workflow is configured.");
        }

        return await _repository.SubmitAsync(
            command with { DatabaseCode = actor.DatabaseCode },
            workflow,
            actor.UserId,
            currentUser.AppCode,
            cancellationToken);
    }

    public Task<ModelApprovalCommandResult> ApproveAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            command with { Decision = "Approve" },
            cancellationToken);

    public Task<ModelApprovalCommandResult> RejectAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            command with { Decision = "Reject" },
            cancellationToken);

    public Task<ModelApprovalCommandResult> ReturnAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            command with { Decision = "Return" },
            cancellationToken);

    public async Task<IReadOnlyList<ModelApprovalQueueItem>>
        GetCurrentApproverQueueAsync(
            CancellationToken cancellationToken = default)
    {
        var actor = await _actor.GetAsync(cancellationToken);
        await _access.DemandOperateAsync(
            actor.DatabaseCode,
            projectCode: null,
            cancellationToken);

        var roleCode = await _workflowService
            .GetCurrentUserWorkflowRoleCodeAsync();

        return await _repository.GetPendingForRoleAsync(
            actor.DatabaseCode,
            roleCode,
            cancellationToken);
    }

    private async Task<ModelApprovalCommandResult> DecideAsync(
        ModelApprovalDecisionCommand command,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(command);

        var actor = await _actor.GetAsync(cancellationToken);
        await _access.DemandOperateAsync(
            actor.DatabaseCode,
            projectCode: null,
            cancellationToken);

        var currentUser = await GetCurrentUserAsync(cancellationToken);
        var runtime = await _repository.GetPendingRuntimeAsync(
            actor.DatabaseCode,
            command.ModelVersionId,
            cancellationToken);

        if (runtime is null)
        {
            return new ModelApprovalCommandResult(
                false,
                "ApprovalRequestNotFound",
                "No pending approval request exists for this model version.");
        }

        var actorRoleCode = await _workflowService
            .GetCurrentUserWorkflowRoleCodeAsync();

        if (!await _workflowService.WorkflowContainsRoleAsync(
                runtime.WorkflowCode,
                actorRoleCode))
        {
            return new ModelApprovalCommandResult(
                false,
                "NotWorkflowApprover",
                "The current user's workflow role is not part of this approval workflow.");
        }

        var roleLevel = await _workflowService.GetRoleLevelAsync(
            runtime.WorkflowCode,
            actorRoleCode);

        var nextRoleCode = string.Equals(
                command.Decision,
                "Approve",
                StringComparison.OrdinalIgnoreCase)
            ? await _workflowService.GetNextRoleAsync(
                runtime.WorkflowCode,
                actorRoleCode)
            : null;

        return await _repository.DecideAsync(
            command with { DatabaseCode = actor.DatabaseCode },
            actor.UserId,
            currentUser.AppCode,
            actorRoleCode,
            roleLevel,
            nextRoleCode,
            cancellationToken);
    }

    private async Task<CurrentUserContext> GetCurrentUserAsync(
        CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        if (!currentUser.HasDatabase)
            throw new InvalidOperationException("The current user's database context is missing.");

        if (string.IsNullOrWhiteSpace(currentUser.AppCode))
            throw new InvalidOperationException("The current user's application context is missing.");

        return currentUser;
    }
}
