using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
//using SmartHouse.Pages.Progresstracking.Milestones.Dtos.Workflow;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using SmartHouse.Pages.Progresstracking.Milestones.Models;
using System.Globalization;
using System.Reflection;
using static SmartHouse.Pages.Progresstracking.Milestones.Constants.MilestoneConstants;

namespace SmartHouse.Pages.Progresstracking.Milestones.Services;

public sealed class MilestoneWorkflowService : IMilestoneWorkflowService
{
    private readonly IDapperExecutor _db;
    private readonly IMilestoneRepository _repository;
    private readonly IProjectContextService _projectContextService;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly IWorkflowService _workflowService;
    private readonly IMilestoneWorkflowNotificationService _notificationService;
    private readonly ILogger<MilestoneWorkflowService> _logger;

    public MilestoneWorkflowService(
        IDapperExecutor db,
        IMilestoneRepository repository,
        IProjectContextService projectContextService,
        ICurrentUserService currentUserService,
        IOnlineUserActionRightsService rightsService,
        IWorkflowService workflowService,
        IMilestoneWorkflowNotificationService notificationService,
        ILogger<MilestoneWorkflowService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<MilestoneOperationResult> SubmitTaskLinkRequestAsync(
        SubmitMilestoneTaskLinkWorkflowRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone task link request is required.");

        if (request.Tasks.Count == 0)
            return MilestoneOperationResult.Fail("Select at least one task to link.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Create,
            "You do not have rights to submit milestone task link requests.",
            cancellationToken);

        var projectId = NormalizeRequired(request.ProjectId, nameof(request.ProjectId));
        var milestoneCode = NormalizeRequired(request.MilestoneCode, nameof(request.MilestoneCode));

        var milestone = await LoadMilestoneForWorkflowAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("This milestone is completed. Reopen it before linking tasks.");

        await EnsureNoPendingSameTypeAsync(
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeTaskLink,
            cancellationToken);

        foreach (var task in request.Tasks)
        {
            task.ProjectId = projectId;
            task.MilestoneCode = milestoneCode;
            task.TaskId = NormalizeRequired(task.TaskId, nameof(task.TaskId));
            task.ParentTaskId = NormalizeNullable(task.ParentTaskId);
            task.LinkType = NormalizeLinkType(task.LinkType);
            task.Weight = ClampDecimal(task.Weight, 0.01m, 100m);
            task.LinkedByUserId = currentUser.UserId;

            var taskExists = await _repository.TaskExistsAsync(
                projectId,
                task.TaskId,
                cancellationToken);

            if (!taskExists)
                return MilestoneOperationResult.Fail($"Task {task.TaskId} does not exist in this project.");

            var alreadyLinked = await _repository.IsTaskLinkedAsync(
                projectId,
                milestoneCode,
                task.TaskId,
                cancellationToken);

            if (alreadyLinked)
                return MilestoneOperationResult.Fail($"Task {task.TaskId} is already linked to this milestone.");
        }

        var workflow = await GetRequiredWorkflowAsync(cancellationToken);
        var requestNo = await GenerateRequestNoAsync(cancellationToken);
        var resourceId = await ResolveWorkflowResourceIdAsync(
            milestone,
            currentUser.UserId,
            cancellationToken);

        await InsertTempRequestHeaderAsync(
            requestNo,
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeTaskLink,
            milestone,
            workflow,
            preparedBy: currentUser.UserId,
            remarks: request.Remarks,
            forceRemarksRequired: false,
            cancellationToken: cancellationToken);

        foreach (var task in request.Tasks)
        {
            await InsertTempTaskRequestAsync(
                requestNo,
                projectId,
                milestoneCode,
                task.TaskId,
                task.ParentTaskId,
                taskName: null,
                requestAction: MilestoneWorkflow.TaskActionLink,
                linkType: task.LinkType,
                weight: task.Weight,
                contributesProgress: task.ContributesProgress,
                reason: request.Remarks,
                preparedBy: currentUser.UserId,
                cancellationToken: cancellationToken);
        }

        await CreatePendingApprovalAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            workflow.FirstRoleCode,
            currentUser.UserId,
            cancellationToken);

        await InsertWorkflowTrailAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailSubmitted,
            level: 0,
            roleName: "Submitted",
            ancode: currentUser.UserId,
            comment: request.Remarks ?? "Milestone task link request submitted.",
            cancellationToken: cancellationToken);

        await InsertMilestoneHistoryAsync(
            projectId,
            milestoneCode,
            "Task Link Requested",
            "Task",
            oldValue: null,
            newValue: $"{request.Tasks.Count} task(s)",
            remarks: request.Remarks ?? "Task link request submitted for approval.",
            performedByUserId: currentUser.UserId,
            cancellationToken: cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyApproverAsync(
            workflow.FirstRoleCode,
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Task link request {requestNo} has been submitted for approval.",
            milestoneCode);
    }

    public async Task<MilestoneOperationResult> SubmitTaskRemovalRequestAsync(
        SubmitMilestoneTaskRemovalWorkflowRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone task removal request is required.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Delete,
            "You do not have rights to submit milestone task removal requests.",
            cancellationToken);

        var projectId = NormalizeRequired(request.ProjectId, nameof(request.ProjectId));
        var milestoneCode = NormalizeRequired(request.MilestoneCode, nameof(request.MilestoneCode));
        var taskId = NormalizeRequired(request.TaskId, nameof(request.TaskId));
        var reason = NormalizeRequired(request.RemovalReason, nameof(request.RemovalReason));

        var milestone = await LoadMilestoneForWorkflowAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("This milestone is completed. Reopen it before removing linked tasks.");

        var isLinked = await _repository.IsTaskLinkedAsync(
            projectId,
            milestoneCode,
            taskId,
            cancellationToken);

        if (!isLinked)
            return MilestoneOperationResult.Fail("The selected task is not linked to this milestone.");

        await EnsureNoPendingTaskActionAsync(
            projectId,
            milestoneCode,
            taskId,
            MilestoneWorkflow.TaskActionRemove,
            cancellationToken);

        var workflow = await GetRequiredWorkflowAsync(cancellationToken);
        var requestNo = await GenerateRequestNoAsync(cancellationToken);
        var resourceId = await ResolveWorkflowResourceIdAsync(
            milestone,
            currentUser.UserId,
            cancellationToken);

        await InsertTempRequestHeaderAsync(
            requestNo,
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeTaskRemoval,
            milestone,
            workflow,
            preparedBy: currentUser.UserId,
            remarks: reason,
            forceRemarksRequired: true,
            cancellationToken: cancellationToken);

        await InsertTempTaskRequestAsync(
            requestNo,
            projectId,
            milestoneCode,
            taskId,
            parentTaskId: null,
            taskName: null,
            requestAction: MilestoneWorkflow.TaskActionRemove,
            linkType: null,
            weight: 0m,
            contributesProgress: false,
            reason: reason,
            preparedBy: currentUser.UserId,
            cancellationToken: cancellationToken);

        await CreatePendingApprovalAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            workflow.FirstRoleCode,
            currentUser.UserId,
            cancellationToken);

        await InsertWorkflowTrailAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailSubmitted,
            level: 0,
            roleName: "Submitted",
            ancode: currentUser.UserId,
            comment: reason,
            cancellationToken: cancellationToken);

        await InsertMilestoneHistoryAsync(
            projectId,
            milestoneCode,
            "Task Removal Requested",
            "Task",
            oldValue: taskId,
            newValue: null,
            remarks: reason,
            performedByUserId: currentUser.UserId,
            cancellationToken: cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyApproverAsync(
            workflow.FirstRoleCode,
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Task removal request {requestNo} has been submitted for approval.",
            milestoneCode);
    }

    public async Task<MilestoneOperationResult> SubmitCompletionRequestAsync(
        SubmitMilestoneCompletionWorkflowRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone completion request is required.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Edit,
            "You do not have rights to submit milestone completion requests.",
            cancellationToken);

        var projectId = NormalizeRequired(request.ProjectId, nameof(request.ProjectId));
        var milestoneCode = NormalizeRequired(request.MilestoneCode, nameof(request.MilestoneCode));

        var milestone = await LoadMilestoneForWorkflowAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("This milestone is already completed.");

        if (milestone.LinkedTaskCount <= 0)
            return MilestoneOperationResult.Fail("A milestone cannot be completed without linked tasks.");

        if (milestone.CompletionPolicy.Equals(
                MilestoneCompletionPolicies.RequireLinkedTasksComplete,
                StringComparison.OrdinalIgnoreCase) &&
            milestone.CompletedTaskCount < milestone.LinkedTaskCount &&
            !request.ForceCompleteWithJustification)
        {
            return MilestoneOperationResult.Fail("All linked tasks must be completed before this milestone can be submitted for completion.");
        }

        if (request.ForceCompleteWithJustification &&
            string.IsNullOrWhiteSpace(request.CompletionRemarks))
        {
            return MilestoneOperationResult.Fail("Remarks are required when force completion is selected.");
        }

        await EnsureNoPendingSameTypeAsync(
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeCompletion,
            cancellationToken);

        var workflow = await GetRequiredWorkflowAsync(cancellationToken);
        var requestNo = await GenerateRequestNoAsync(cancellationToken);
        var resourceId = await ResolveWorkflowResourceIdAsync(
            milestone,
            currentUser.UserId,
            cancellationToken);

        await InsertTempRequestHeaderAsync(
            requestNo,
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeCompletion,
            milestone,
            workflow,
            preparedBy: currentUser.UserId,
            remarks: request.CompletionRemarks,
            forceRemarksRequired: request.ForceCompleteWithJustification,
            cancellationToken: cancellationToken);

        await CreatePendingApprovalAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            workflow.FirstRoleCode,
            currentUser.UserId,
            cancellationToken);

        await InsertWorkflowTrailAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailSubmitted,
            level: 0,
            roleName: "Submitted",
            ancode: currentUser.UserId,
            comment: request.CompletionRemarks ?? "Milestone completion request submitted.",
            cancellationToken: cancellationToken);

        await InsertMilestoneHistoryAsync(
            projectId,
            milestoneCode,
            "Completion Requested",
            "Milestone",
            oldValue: milestone.Status,
            newValue: "Pending Completion Approval",
            remarks: request.CompletionRemarks ?? "Milestone completion request submitted for approval.",
            performedByUserId: currentUser.UserId,
            cancellationToken: cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyApproverAsync(
            workflow.FirstRoleCode,
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Milestone completion request {requestNo} has been submitted for approval.",
            milestoneCode);
    }

    public async Task<MilestoneOperationResult> SubmitReopenRequestAsync(
        SubmitMilestoneReopenWorkflowRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone reopen request is required.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Edit,
            "You do not have rights to submit milestone reopen requests.",
            cancellationToken);

        var projectId = NormalizeRequired(request.ProjectId, nameof(request.ProjectId));
        var milestoneCode = NormalizeRequired(request.MilestoneCode, nameof(request.MilestoneCode));
        var reason = NormalizeRequired(request.ReopenReason, nameof(request.ReopenReason));

        var milestone = await LoadMilestoneForWorkflowAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (!milestone.IsCompleted)
            return MilestoneOperationResult.Fail("Only completed milestones can be reopened.");

        await EnsureNoPendingSameTypeAsync(
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeReopen,
            cancellationToken);

        var workflow = await GetRequiredWorkflowAsync(cancellationToken);
        var requestNo = await GenerateRequestNoAsync(cancellationToken);
        var resourceId = await ResolveWorkflowResourceIdAsync(
            milestone,
            currentUser.UserId,
            cancellationToken);

        await InsertTempRequestHeaderAsync(
            requestNo,
            projectId,
            milestoneCode,
            MilestoneWorkflow.RequestTypeReopen,
            milestone,
            workflow,
            preparedBy: currentUser.UserId,
            remarks: reason,
            forceRemarksRequired: true,
            cancellationToken: cancellationToken);

        await CreatePendingApprovalAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            workflow.FirstRoleCode,
            currentUser.UserId,
            cancellationToken);

        await InsertWorkflowTrailAsync(
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailSubmitted,
            level: 0,
            roleName: "Submitted",
            ancode: currentUser.UserId,
            comment: reason,
            cancellationToken: cancellationToken);

        await InsertMilestoneHistoryAsync(
            projectId,
            milestoneCode,
            "Reopen Requested",
            "Milestone",
            oldValue: milestone.Status,
            newValue: "Pending Reopen Approval",
            remarks: reason,
            performedByUserId: currentUser.UserId,
            cancellationToken: cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyApproverAsync(
            workflow.FirstRoleCode,
            requestNo,
            resourceId,
            workflow.WorkflowCode,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Milestone reopen request {requestNo} has been submitted for approval.",
            milestoneCode);
    }

    public async Task<IReadOnlyList<MilestoneWorkflowRequestRow>> GetPendingForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Approve,
            "You do not have rights to approve milestone requests.",
            cancellationToken);

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<MilestoneWorkflowRequestRow>();

        const string sql = """
            SELECT
                t.autonumber AS AutoNumber,
                t.reqno AS RequestNo,
                t.projectid AS ProjectId,
                t.milestonecode AS MilestoneCode,
                COALESCE(pm.milestonename, t.milestonecode) AS MilestoneName,
                t.requesttype AS RequestType,
                t.status AS Status,
                t.preparedby AS PreparedBy,
                t.requestdate AS RequestDate,
                t.workflowcode AS WorkflowCode,
                pa.rolecode AS CurrentRoleCode,
                pa.resourceid AS ResourceId,
                t.remarks AS Remarks,
                (
                    SELECT COUNT(1)
                    FROM tempprojectmilestonetaskrequest d
                    WHERE d.reqno = t.reqno
                ) AS TaskCount
            FROM pendingapproval pa
            INNER JOIN tempprojectmilestonerequest t
                ON t.reqno = pa.refno
               AND t.status = '0'
            LEFT JOIN projectmilestones pm
                ON pm.projectid = t.projectid
               AND pm.milestonecode = t.milestonecode
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
            ORDER BY t.requestdate DESC, t.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<MilestoneWorkflowRequestRow>(
            sql,
            new
            {
                Module = MilestoneWorkflow.ModuleName,
                SubModule = MilestoneWorkflow.SubModuleName,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<MilestoneWorkflowReviewModel?> GetReviewAsync(
        string requestNo,
        CancellationToken cancellationToken = default)
    {
        requestNo = NormalizeRequired(requestNo, nameof(requestNo));

        const string headerSql = """
            SELECT
                t.autonumber AS AutoNumber,
                t.reqno AS RequestNo,
                t.projectid AS ProjectId,
                t.milestonecode AS MilestoneCode,
                COALESCE(pm.milestonename, t.milestonecode) AS MilestoneName,
                t.requesttype AS RequestType,
                t.status AS Status,
                t.preparedby AS PreparedBy,
                t.requestdate AS RequestDate,
                t.workflowcode AS WorkflowCode,
                t.remarks AS Remarks
            FROM tempprojectmilestonerequest t
            LEFT JOIN projectmilestones pm
                ON pm.projectid = t.projectid
               AND pm.milestonecode = t.milestonecode
            WHERE t.reqno = @RequestNo
            LIMIT 1;
            """;

        var header = await _db.QueryFirstOrDefaultAsync<MilestoneWorkflowRequestRow>(
            headerSql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);

        if (header is null)
            return null;

        const string taskSql = """
            SELECT
                autonumber AS AutoNumber,
                reqno AS RequestNo,
                projectid AS ProjectId,
                milestonecode AS MilestoneCode,
                taskid AS TaskId,
                parenttaskid AS ParentTaskId,
                taskname AS TaskName,
                requestaction AS RequestAction,
                linktype AS LinkType,
                weight AS Weight,
                contributesprogress AS ContributesProgress,
                reason AS Reason
            FROM tempprojectmilestonetaskrequest
            WHERE reqno = @RequestNo
            ORDER BY autonumber;
            """;

        var tasks = await _db.QueryAsync<MilestoneWorkflowTaskRequestRow>(
            taskSql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);

        return new MilestoneWorkflowReviewModel
        {
            Header = header,
            Tasks = tasks.ToList()
        };
    }

    public async Task<MilestoneOperationResult> ApproveAsync(
        MilestoneWorkflowDecision decision,
        CancellationToken cancellationToken = default)
    {
        if (decision is null)
            return MilestoneOperationResult.Fail("Approval decision is required.");

        var requestNo = NormalizeRequired(decision.RequestNo, nameof(decision.RequestNo));
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Approve,
            "You do not have rights to approve milestone requests.",
            cancellationToken);

        var runtime = await LoadRuntimeAsync(requestNo, cancellationToken);

        if (!runtime.Status.Equals(MilestoneWorkflow.StatusSubmitted, StringComparison.OrdinalIgnoreCase))
            return MilestoneOperationResult.Fail("This request is no longer pending approval.");

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            throw new UnauthorizedAccessException("Your workflow approval role could not be resolved.");

        var pending = await GetCurrentPendingApprovalAsync(requestNo, cancellationToken);

        if (pending is null)
            return MilestoneOperationResult.Fail("This request is no longer pending approval.");

        if (!pending.RoleCode.Equals(roleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval role.");

        var approvalResourceId = RequireResourceId(
            pending.ResourceId,
            $"request {requestNo}");

        var currentLevel = await _workflowService.GetRoleLevelAsync(runtime.WorkflowCode, roleCode);
        var nextRole = await _workflowService.GetNextRoleAsync(runtime.WorkflowCode, roleCode);

        await InsertWorkflowTrailAsync(
            requestNo,
            approvalResourceId,
            runtime.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailApproved,
            currentLevel,
            roleName: roleCode,
            ancode: roleCode,
            comment: decision.Remarks,
            cancellationToken: cancellationToken);

        await MovePendingApprovalAsync(
            requestNo,
            runtime.WorkflowCode,
            roleCode,
            nextRole,
            runtime.PreparedBy,
            approvalResourceId,
            cancellationToken);

        if (!string.IsNullOrWhiteSpace(nextRole))
        {
            await NotifySafelyAsync(() => _notificationService.NotifyApproverAsync(
                nextRole,
                requestNo,
                approvalResourceId,
                runtime.WorkflowCode,
                cancellationToken));

            return MilestoneOperationResult.Ok(
                $"Request {requestNo} approved and moved to the next approver.",
                runtime.MilestoneCode);
        }

        await FinalizeApprovedRequestAsync(
            runtime,
            currentUser.UserId,
            decision.Remarks,
            cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyRequesterApprovedAsync(
            runtime.RequestNo,
            approvalResourceId,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Request {requestNo} fully approved.",
            runtime.MilestoneCode);
    }

    public async Task<MilestoneOperationResult> RejectAsync(
        MilestoneWorkflowDecision decision,
        CancellationToken cancellationToken = default)
    {
        if (decision is null)
            return MilestoneOperationResult.Fail("Rejection decision is required.");

        var requestNo = NormalizeRequired(decision.RequestNo, nameof(decision.RequestNo));
        var remarks = NormalizeRequired(decision.Remarks, nameof(decision.Remarks));
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Approve,
            "You do not have rights to reject milestone requests.",
            cancellationToken);

        var runtime = await LoadRuntimeAsync(requestNo, cancellationToken);
        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
            throw new UnauthorizedAccessException("Your workflow approval role could not be resolved.");

        var pending = await GetCurrentPendingApprovalAsync(requestNo, cancellationToken);

        if (pending is null)
            return MilestoneOperationResult.Fail("This request is no longer pending approval.");

        if (!pending.RoleCode.Equals(roleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval role.");

        var approvalResourceId = RequireResourceId(
            pending.ResourceId,
            $"request {requestNo}");

        var currentLevel = await _workflowService.GetRoleLevelAsync(runtime.WorkflowCode, roleCode);

        await InsertWorkflowTrailAsync(
            requestNo,
            approvalResourceId,
            runtime.WorkflowCode,
            currentUser.UserId,
            MilestoneWorkflow.TrailRejected,
            currentLevel,
            roleName: roleCode,
            ancode: roleCode,
            comment: remarks,
            cancellationToken: cancellationToken);

        await DeletePendingApprovalAsync(
            requestNo,
            roleCode,
            cancellationToken);

        const string sql = """
            UPDATE tempprojectmilestonerequest
            SET
                status = '2',
                rejectedby = @RejectedBy,
                rejecteddate = UTC_TIMESTAMP(),
                approvalremarks = @Remarks
            WHERE reqno = @RequestNo;

            UPDATE tempprojectmilestonetaskrequest
            SET status = '2'
            WHERE reqno = @RequestNo;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                RejectedBy = currentUser.UserId,
                Remarks = remarks
            },
            cancellationToken: cancellationToken);

        await InsertMilestoneHistoryAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            "Workflow Rejected",
            "Milestone Workflow",
            oldValue: runtime.RequestType,
            newValue: "Rejected",
            remarks: remarks,
            performedByUserId: currentUser.UserId,
            cancellationToken: cancellationToken);

        await NotifySafelyAsync(() => _notificationService.NotifyRequesterRejectedAsync(
            runtime.RequestNo,
            approvalResourceId,
            remarks,
            cancellationToken));

        return MilestoneOperationResult.Ok(
            $"Request {requestNo} rejected.",
            runtime.MilestoneCode);
    }

    private async Task FinalizeApprovedRequestAsync(
        MilestoneWorkflowRuntime runtime,
        string approvedByUserId,
        string? approvalRemarks,
        CancellationToken cancellationToken)
    {
        switch (runtime.RequestType)
        {
            case MilestoneWorkflow.RequestTypeTaskLink:
                await FinalizeTaskLinkAsync(runtime, approvedByUserId, cancellationToken);
                break;

            case MilestoneWorkflow.RequestTypeTaskRemoval:
                await FinalizeTaskRemovalAsync(runtime, approvedByUserId, cancellationToken);
                break;

            case MilestoneWorkflow.RequestTypeCompletion:
                await FinalizeCompletionAsync(runtime, approvedByUserId, cancellationToken);
                break;

            case MilestoneWorkflow.RequestTypeReopen:
                await FinalizeReopenAsync(runtime, approvedByUserId, cancellationToken);
                break;

            default:
                throw new InvalidOperationException($"Unsupported milestone request type '{runtime.RequestType}'.");
        }

        const string sql = """
            UPDATE tempprojectmilestonerequest
            SET
                status = '1',
                approvedby = @ApprovedBy,
                approveddate = UTC_TIMESTAMP(),
                approvalremarks = @ApprovalRemarks
            WHERE reqno = @RequestNo;

            UPDATE tempprojectmilestonetaskrequest
            SET status = '1'
            WHERE reqno = @RequestNo;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = runtime.RequestNo,
                ApprovedBy = approvedByUserId,
                ApprovalRemarks = NormalizeNullable(approvalRemarks)
            },
            cancellationToken: cancellationToken);
    }

    private async Task FinalizeTaskLinkAsync(
        MilestoneWorkflowRuntime runtime,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        var taskRows = await LoadTempTaskRowsAsync(runtime.RequestNo, cancellationToken);

        foreach (var task in taskRows)
        {
            if (!task.RequestAction.Equals(MilestoneWorkflow.TaskActionLink, StringComparison.OrdinalIgnoreCase))
                continue;

            var alreadyLinked = await _repository.IsTaskLinkedAsync(
                runtime.ProjectId,
                runtime.MilestoneCode,
                task.TaskId,
                cancellationToken);

            if (alreadyLinked)
                continue;

            await _repository.LinkTaskAsync(new LinkMilestoneTaskRequest
            {
                ProjectId = runtime.ProjectId,
                MilestoneCode = runtime.MilestoneCode,
                TaskId = task.TaskId,
                ParentTaskId = task.ParentTaskId,
                LinkType = task.LinkType ?? MilestoneTaskLinkTypes.Required,
                Weight = task.Weight,
                ContributesProgress = task.ContributesProgress,
                LinkedByUserId = runtime.PreparedBy
            }, cancellationToken);

            await InsertMilestoneHistoryAsync(
                runtime.ProjectId,
                runtime.MilestoneCode,
                MilestoneHistoryActions.TaskLinked,
                "Task",
                oldValue: null,
                newValue: task.TaskId,
                remarks: $"Task linked after workflow approval. Request: {runtime.RequestNo}. Approved by {approvedByUserId}.",
                performedByUserId: approvedByUserId,
                cancellationToken: cancellationToken);
        }

        await _repository.RefreshMilestoneComputedValuesAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            cancellationToken);
    }

    private async Task FinalizeTaskRemovalAsync(
        MilestoneWorkflowRuntime runtime,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        var task = (await LoadTempTaskRowsAsync(runtime.RequestNo, cancellationToken))
            .FirstOrDefault(item => item.RequestAction.Equals(
                MilestoneWorkflow.TaskActionRemove,
                StringComparison.OrdinalIgnoreCase));

        if (task is null)
            throw new InvalidOperationException("Task removal request has no task details.");

        await _repository.RemoveLinkedTaskAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            task.TaskId,
            approvedByUserId,
            runtime.Remarks ?? task.Reason ?? "Task removal approved.",
            cancellationToken);

        await InsertMilestoneHistoryAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            MilestoneHistoryActions.TaskRemoved,
            "Task",
            oldValue: task.TaskId,
            newValue: null,
            remarks: $"Task removed after workflow approval. Request: {runtime.RequestNo}.",
            performedByUserId: approvedByUserId,
            cancellationToken: cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            cancellationToken);
    }

    private async Task FinalizeCompletionAsync(
        MilestoneWorkflowRuntime runtime,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        await _repository.CompleteMilestoneAsync(new CompleteMilestoneRequest
        {
            ProjectId = runtime.ProjectId,
            MilestoneCode = runtime.MilestoneCode,
            CompletedByUserId = approvedByUserId,
            CompletionRemarks = runtime.Remarks,
            ForceCompleteWithJustification = runtime.ForceRemarksRequired
        }, cancellationToken);

        await InsertMilestoneHistoryAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            MilestoneHistoryActions.Completed,
            "Milestone",
            oldValue: runtime.MilestoneStatus,
            newValue: MilestoneStatuses.Completed,
            remarks: $"Milestone completed after workflow approval. Request: {runtime.RequestNo}.",
            performedByUserId: approvedByUserId,
            cancellationToken: cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            cancellationToken);
    }

    private async Task FinalizeReopenAsync(
        MilestoneWorkflowRuntime runtime,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        await _repository.ReopenMilestoneAsync(new ReopenMilestoneRequest
        {
            ProjectId = runtime.ProjectId,
            MilestoneCode = runtime.MilestoneCode,
            ReopenedByUserId = approvedByUserId,
            ReopenReason = runtime.Remarks ?? "Milestone reopen approved."
        }, cancellationToken);

        await InsertMilestoneHistoryAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            MilestoneHistoryActions.Reopened,
            "Milestone",
            oldValue: MilestoneStatuses.Completed,
            newValue: MilestoneStatuses.Reopened,
            remarks: $"Milestone reopened after workflow approval. Request: {runtime.RequestNo}.",
            performedByUserId: approvedByUserId,
            cancellationToken: cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            runtime.ProjectId,
            runtime.MilestoneCode,
            cancellationToken);
    }

    private async Task<ProjectMilestoneModel> LoadMilestoneForWorkflowAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken)
    {
        await EnsureProjectContextAllowsAsync(projectId, cancellationToken);

        var milestone = await _repository.GetMilestoneAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (milestone is null)
            throw new InvalidOperationException("Milestone was not found.");

        if (!milestone.IsActive)
            throw new InvalidOperationException("Milestone is inactive.");

        return milestone;
    }

    private async Task EnsureProjectContextAllowsAsync(
        string projectId,
        CancellationToken cancellationToken)
    {
        var projectScope = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectScope.HasProject)
            throw new InvalidOperationException("Select a project before working with milestones.");

        if (!projectScope.IsAllProjects &&
            !projectScope.ProjectId.Equals(projectId, StringComparison.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException("This milestone is outside the selected project context.");
        }
    }

    private async Task EnsureRightAsync(
        string userId,
        UserAccessRight right,
        string errorMessage,
        CancellationToken cancellationToken)
    {
        var allowed = await _rightsService.HasPermissionAsync(
            userId,
            MilestoneWorkflow.RightCode,
            right,
            cancellationToken);

        if (!allowed)
            throw new UnauthorizedAccessException(errorMessage);
    }

    private async Task<CurrentUserContext> GetRequiredCurrentUserAsync(
        CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated ||
            !currentUser.HasUser ||
            string.IsNullOrWhiteSpace(currentUser.UserId))
        {
            throw new UnauthorizedAccessException("You must be logged in to perform this action.");
        }

        return currentUser;
    }

    private async Task<MilestoneWorkflowSetup> GetRequiredWorkflowAsync(
        CancellationToken cancellationToken)
    {
        var workflow = await _workflowService.GetActiveWorkflowAsync(
            MilestoneWorkflow.FlowTypeCode);

        if (workflow is null)
            throw new InvalidOperationException("No active milestone workflow has been configured.");

        var workflowCode = ReadPropertyValue(workflow, "WorkflowCode");
        var firstRoleCode = ReadPropertyValue(workflow, "FirstRoleCode");
        var level1Role = ReadPropertyValue(workflow, "Level1Role");
        var level2Role = ReadPropertyValue(workflow, "Level2Role");
        var level3Role = ReadPropertyValue(workflow, "Level3Role");
        var level4Role = ReadPropertyValue(workflow, "Level4Role");
        var level5Role = ReadPropertyValue(workflow, "Level5Role");

        if (string.IsNullOrWhiteSpace(firstRoleCode))
            firstRoleCode = level1Role;

        if (string.IsNullOrWhiteSpace(level1Role))
            level1Role = firstRoleCode;

        if (string.IsNullOrWhiteSpace(workflowCode))
            throw new InvalidOperationException("Milestone workflow code is missing.");

        if (string.IsNullOrWhiteSpace(firstRoleCode))
            throw new InvalidOperationException("Milestone workflow level 1 role is missing.");

        return new MilestoneWorkflowSetup
        {
            WorkflowCode = workflowCode,
            FirstRoleCode = firstRoleCode,
            Level1Role = level1Role,
            Level2Role = level2Role,
            Level3Role = level3Role,
            Level4Role = level4Role,
            Level5Role = level5Role
        };
    }

    private async Task<int> ResolveWorkflowResourceIdAsync(
        ProjectMilestoneModel milestone,
        string userId,
        CancellationToken cancellationToken)
    {
        if (milestone.OwnerResourceId.HasValue && milestone.OwnerResourceId.Value > 0)
            return milestone.OwnerResourceId.Value;

        if (int.TryParse(userId, NumberStyles.Integer, CultureInfo.InvariantCulture, out var resourceId) &&
            resourceId > 0)
        {
            return resourceId;
        }

        const string sql = """
            SELECT resourceid
            FROM resources
            WHERE CAST(resourceid AS CHAR) = @UserId
            LIMIT 1;
            """;

        var dbResourceId = await _db.QueryFirstOrDefaultAsync<int?>(
            sql,
            new { UserId = userId },
            cancellationToken: cancellationToken);

        if (dbResourceId.HasValue && dbResourceId.Value > 0)
            return dbResourceId.Value;

        throw new InvalidOperationException(
            "Unable to resolve a resource id for workflow approval. Assign a milestone owner or ensure the current user is linked to a resource.");
    }

    private async Task InsertTempRequestHeaderAsync(
        string requestNo,
        string projectId,
        string milestoneCode,
        string requestType,
        ProjectMilestoneModel milestone,
        MilestoneWorkflowSetup workflow,
        string preparedBy,
        string? remarks,
        bool forceRemarksRequired,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO tempprojectmilestonerequest
            (
                reqno,
                projectid,
                milestonecode,
                requesttype,
                milestonename,
                description,
                plannedstartdate,
                plannedfinishdate,
                baselinefinishdate,
                priority,
                ownerresourceid,
                owneruserid,
                completionpolicy,
                forceremarksrequired,
                remarks,
                status,
                preparedby,
                requestdate,
                workflowcode,
                level1role,
                level2role,
                level3role,
                level4role,
                level5role
            )
            VALUES
            (
                @RequestNo,
                @ProjectId,
                @MilestoneCode,
                @RequestType,
                @MilestoneName,
                @Description,
                @PlannedStartDate,
                @PlannedFinishDate,
                @BaselineFinishDate,
                @Priority,
                @OwnerResourceId,
                @OwnerUserId,
                @CompletionPolicy,
                @ForceRemarksRequired,
                @Remarks,
                '0',
                @PreparedBy,
                UTC_TIMESTAMP(),
                @WorkflowCode,
                @Level1Role,
                @Level2Role,
                @Level3Role,
                @Level4Role,
                @Level5Role
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                RequestType = requestType,
                milestone.MilestoneName,
                milestone.Description,
                milestone.PlannedStartDate,
                milestone.PlannedFinishDate,
                milestone.BaselineFinishDate,
                milestone.Priority,
                milestone.OwnerResourceId,
                milestone.OwnerUserId,
                milestone.CompletionPolicy,
                ForceRemarksRequired = forceRemarksRequired,
                Remarks = NormalizeNullable(remarks),
                PreparedBy = preparedBy,
                workflow.WorkflowCode,
                workflow.Level1Role,
                workflow.Level2Role,
                workflow.Level3Role,
                workflow.Level4Role,
                workflow.Level5Role
            },
            cancellationToken: cancellationToken);
    }

    private async Task InsertTempTaskRequestAsync(
        string requestNo,
        string projectId,
        string milestoneCode,
        string taskId,
        string? parentTaskId,
        string? taskName,
        string requestAction,
        string? linkType,
        decimal weight,
        bool contributesProgress,
        string? reason,
        string preparedBy,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO tempprojectmilestonetaskrequest
            (
                reqno,
                projectid,
                milestonecode,
                taskid,
                parenttaskid,
                taskname,
                requestaction,
                linktype,
                weight,
                contributesprogress,
                reason,
                status,
                preparedby,
                requestdate
            )
            VALUES
            (
                @RequestNo,
                @ProjectId,
                @MilestoneCode,
                @TaskId,
                @ParentTaskId,
                @TaskName,
                @RequestAction,
                @LinkType,
                @Weight,
                @ContributesProgress,
                @Reason,
                '0',
                @PreparedBy,
                UTC_TIMESTAMP()
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                TaskId = taskId,
                ParentTaskId = NormalizeNullable(parentTaskId),
                TaskName = NormalizeNullable(taskName),
                RequestAction = requestAction,
                LinkType = NormalizeNullable(linkType),
                Weight = weight,
                ContributesProgress = contributesProgress,
                Reason = NormalizeNullable(reason),
                PreparedBy = preparedBy
            },
            cancellationToken: cancellationToken);
    }

    private async Task CreatePendingApprovalAsync(
        string requestNo,
        int resourceId,
        string workflowCode,
        string firstRoleCode,
        string senderCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
        INSERT INTO pendingapproval
        (
            module,
            refno,
            rolecode,
            workflowcode,
            timestamp,
            sendercode,
            resourceid,
            submodule
        )
        VALUES
        (
            @Module,
            @RequestNo,
            @RoleCode,
            @WorkflowCode,
            UTC_TIMESTAMP(),
            @SenderCode,
            @ResourceId,
            @SubModule
        );
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Module = MilestoneWorkflow.ModuleName,
                RequestNo = requestNo,
                RoleCode = firstRoleCode,
                WorkflowCode = workflowCode,
                SenderCode = senderCode,
                ResourceId = resourceId,
                SubModule = MilestoneWorkflow.SubModuleName
            },
            cancellationToken: cancellationToken);
    }

    private async Task MovePendingApprovalAsync(
        string requestNo,
        string workflowCode,
        string currentRoleCode,
        string? nextRoleCode,
        string senderCode,
        int resourceId,
        CancellationToken cancellationToken)
    {
        await DeletePendingApprovalAsync(
            requestNo,
            currentRoleCode,
            cancellationToken);

        if (string.IsNullOrWhiteSpace(nextRoleCode))
            return;

        await CreatePendingApprovalAsync(
            requestNo,
            resourceId,
            workflowCode,
            nextRoleCode,
            senderCode,
            cancellationToken);
    }

    private async Task DeletePendingApprovalAsync(
        string requestNo,
        string roleCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            DELETE FROM pendingapproval
            WHERE refno = @RequestNo
              AND module = @Module
              AND submodule = @SubModule
              AND rolecode = @RoleCode;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                Module = MilestoneWorkflow.ModuleName,
                SubModule = MilestoneWorkflow.SubModuleName,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);
    }

    private async Task<PendingApprovalRuntime?> GetCurrentPendingApprovalAsync(
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                refno AS RequestNo,
                rolecode AS RoleCode,
                workflowcode AS WorkflowCode,
                sendercode AS SenderCode,
                resourceid AS ResourceId,
                submodule AS SubModule
            FROM pendingapproval
            WHERE refno = @RequestNo
              AND module = @Module
              AND submodule = @SubModule
            ORDER BY timestamp DESC, autonumber DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<PendingApprovalRuntime>(
            sql,
            new
            {
                RequestNo = requestNo,
                Module = MilestoneWorkflow.ModuleName,
                SubModule = MilestoneWorkflow.SubModuleName
            },
            cancellationToken: cancellationToken);
    }

    private async Task InsertWorkflowTrailAsync(
        string requestNo,
        int resourceId,
        string workflowCode,
        string appCode,
        string action,
        int level,
        string roleName,
        string ancode,
        string? comment,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO workflowtrail
            (
                reqno,
                resourceid,
                workflowcode,
                appcode,
                action,
                comment,
                actiontime,
                level,
                rolename,
                rolecode
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @WorkflowCode,
                @AppCode,
                @Action,
                @Comment,
                UTC_TIMESTAMP(),
                @Level,
                @RoleName,
                @Rolecode
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId,
                WorkflowCode = workflowCode,
                AppCode = appCode,
                Action = action,
                Comment = NormalizeNullable(comment),
                Level = level,
                RoleName = roleName,
                Rolecode = ancode
            },
            cancellationToken: cancellationToken);
    }
    public async Task<MilestoneApprovalAccessModel> GetCurrentApprovalAccessAsync(
    CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var hasApproveRight = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            MilestoneWorkflow.RightCode,
            UserAccessRight.Approve,
            cancellationToken);

        if (!hasApproveRight)
        {
            return new MilestoneApprovalAccessModel
            {
                CanApprove = false,
                Message = "User does not have milestone approval rights."
            };
        }

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        if (string.IsNullOrWhiteSpace(roleCode))
        {
            return new MilestoneApprovalAccessModel
            {
                CanApprove = false,
                Message = "User does not have a workflow role."
            };
        }

        var workflow = await GetRequiredWorkflowAsync(cancellationToken);

        if (!workflow.HasRole(roleCode))
        {
            return new MilestoneApprovalAccessModel
            {
                CanApprove = false,
                CurrentRoleCode = roleCode,
                Message = "User workflow role is not part of the milestone approval workflow."
            };
        }

        var pending = await GetPendingForCurrentApproverAsync(cancellationToken);

        return new MilestoneApprovalAccessModel
        {
            CanApprove = true,
            CurrentRoleCode = roleCode,
            PendingCount = pending.Count,
            PendingRequests = pending.ToList()
        };
    }

    private async Task InsertMilestoneHistoryAsync(
        string projectId,
        string milestoneCode,
        string actionType,
        string fieldName,
        string? oldValue,
        string? newValue,
        string remarks,
        string performedByUserId,
        CancellationToken cancellationToken)
    {
        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = projectId,
            MilestoneCode = milestoneCode,
            ActionType = actionType,
            FieldName = fieldName,
            OldValue = oldValue,
            NewValue = newValue,
            Remarks = remarks,
            PerformedByUserId = performedByUserId,
            Source = "MilestoneWorkflow"
        }, cancellationToken);
    }

    private async Task<MilestoneWorkflowRuntime> LoadRuntimeAsync(
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                t.reqno AS RequestNo,
                t.projectid AS ProjectId,
                t.milestonecode AS MilestoneCode,
                t.requesttype AS RequestType,
                t.status AS Status,
                t.preparedby AS PreparedBy,
                t.workflowcode AS WorkflowCode,
                t.remarks AS Remarks,
                t.forceremarksrequired AS ForceRemarksRequired,
                pm.status AS MilestoneStatus
            FROM tempprojectmilestonerequest t
            LEFT JOIN projectmilestones pm
                ON pm.projectid = t.projectid
               AND pm.milestonecode = t.milestonecode
            WHERE t.reqno = @RequestNo
            LIMIT 1;
            """;

        var runtime = await _db.QueryFirstOrDefaultAsync<MilestoneWorkflowRuntime>(
            sql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);

        if (runtime is null)
            throw new InvalidOperationException("Milestone workflow request was not found.");

        return runtime;
    }

    private async Task<IReadOnlyList<MilestoneWorkflowTaskRequestRow>> LoadTempTaskRowsAsync(
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                reqno AS RequestNo,
                projectid AS ProjectId,
                milestonecode AS MilestoneCode,
                taskid AS TaskId,
                parenttaskid AS ParentTaskId,
                taskname AS TaskName,
                requestaction AS RequestAction,
                linktype AS LinkType,
                weight AS Weight,
                contributesprogress AS ContributesProgress,
                reason AS Reason
            FROM tempprojectmilestonetaskrequest
            WHERE reqno = @RequestNo
            ORDER BY autonumber;
            """;

        var rows = await _db.QueryAsync<MilestoneWorkflowTaskRequestRow>(
            sql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task EnsureNoPendingSameTypeAsync(
        string projectId,
        string milestoneCode,
        string requestType,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM tempprojectmilestonerequest
            WHERE projectid = @ProjectId
              AND milestonecode = @MilestoneCode
              AND requesttype = @RequestType
              AND status = '0';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                RequestType = requestType
            },
            cancellationToken: cancellationToken);

        if (count > 0)
            throw new InvalidOperationException($"There is already a pending {requestType} request for this milestone.");
    }

    private async Task EnsureNoPendingTaskActionAsync(
        string projectId,
        string milestoneCode,
        string taskId,
        string requestAction,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM tempprojectmilestonerequest h
            INNER JOIN tempprojectmilestonetaskrequest d
                ON d.reqno = h.reqno
            WHERE h.projectid = @ProjectId
              AND h.milestonecode = @MilestoneCode
              AND d.taskid = @TaskId
              AND d.requestaction = @RequestAction
              AND h.status = '0'
              AND d.status = '0';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectId = projectId,
                MilestoneCode = milestoneCode,
                TaskId = taskId,
                RequestAction = requestAction
            },
            cancellationToken: cancellationToken);

        if (count > 0)
            throw new InvalidOperationException("There is already a pending request for this task.");
    }

    private async Task<string> GenerateRequestNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT reqno
            FROM tempprojectmilestonerequest
            WHERE reqno REGEXP '^MSR-[0-9]+$'
            ORDER BY CAST(SUBSTRING(reqno, 5) AS UNSIGNED) DESC
            LIMIT 1;
            """;

        var last = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        var next = 1;

        if (!string.IsNullOrWhiteSpace(last) &&
            int.TryParse(
                last.Replace("MSR-", string.Empty, StringComparison.OrdinalIgnoreCase),
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var number))
        {
            next = number + 1;
        }

        return $"MSR-{next:D6}";
    }

    private static int RequireResourceId(int? resourceId, string context)
    {
        if (!resourceId.HasValue || resourceId.Value <= 0)
            throw new InvalidOperationException($"A valid resource id is required for {context}.");

        return resourceId.Value;
    }

    private static string NormalizeRequired(string? value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value.Trim();
    }

    private static string? NormalizeNullable(string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static string NormalizeLinkType(string? value)
    {
        if (value?.Equals(MilestoneTaskLinkTypes.Supporting, StringComparison.OrdinalIgnoreCase) == true)
            return MilestoneTaskLinkTypes.Supporting;

        if (value?.Equals(MilestoneTaskLinkTypes.Optional, StringComparison.OrdinalIgnoreCase) == true)
            return MilestoneTaskLinkTypes.Optional;

        return MilestoneTaskLinkTypes.Required;
    }

    private static decimal ClampDecimal(decimal value, decimal min, decimal max)
    {
        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private static string ReadPropertyValue(object source, string propertyName)
    {
        if (source is IDictionary<string, object?> dictionary)
        {
            var item = dictionary
                .FirstOrDefault(entry => entry.Key.Equals(propertyName, StringComparison.OrdinalIgnoreCase));

            return Convert.ToString(item.Value, CultureInfo.InvariantCulture)?.Trim() ?? string.Empty;
        }

        var property = source.GetType().GetProperty(
            propertyName,
            BindingFlags.Instance | BindingFlags.Public | BindingFlags.IgnoreCase);

        if (property is null)
            return string.Empty;

        return Convert.ToString(property.GetValue(source), CultureInfo.InvariantCulture)?.Trim()
               ?? string.Empty;
    }

    private async Task NotifySafelyAsync(Func<Task> action)
    {
        try
        {
            await action();
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Milestone workflow notification failed.");
        }
    }

    private sealed class MilestoneWorkflowSetup
    {
        public string WorkflowCode { get; init; } = string.Empty;
        public string FirstRoleCode { get; init; } = string.Empty;
        public string Level1Role { get; init; } = string.Empty;
        public string Level2Role { get; init; } = string.Empty;
        public string Level3Role { get; init; } = string.Empty;
        public string Level4Role { get; init; } = string.Empty;
        public string Level5Role { get; init; } = string.Empty;
        public bool HasRole(string roleCode)
        {
            if (string.IsNullOrWhiteSpace(roleCode))
                return false;

            return Level1Role.Equals(roleCode, StringComparison.OrdinalIgnoreCase) ||
                   Level2Role.Equals(roleCode, StringComparison.OrdinalIgnoreCase) ||
                   Level3Role.Equals(roleCode, StringComparison.OrdinalIgnoreCase) ||
                   Level4Role.Equals(roleCode, StringComparison.OrdinalIgnoreCase) ||
                   Level5Role.Equals(roleCode, StringComparison.OrdinalIgnoreCase);
        }
    }

    private sealed class MilestoneWorkflowRuntime
    {
        public string RequestNo { get; set; } = string.Empty;
        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;
        public string RequestType { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string PreparedBy { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;
        public string? Remarks { get; set; }
        public bool ForceRemarksRequired { get; set; }
        public string? MilestoneStatus { get; set; }
    }

    private sealed class PendingApprovalRuntime
    {
        public string RequestNo { get; set; } = string.Empty;
        public string RoleCode { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;
        public string SenderCode { get; set; } = string.Empty;
        public int? ResourceId { get; set; }
        public string SubModule { get; set; } = string.Empty;
    }
}