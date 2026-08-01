using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Model;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using static SmartHouse.Pages.Projectinitialization.Resources.Dtos.ResourceAllocationLifecycleDtos;


namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation.Services;

public sealed class ResourceAllocationLifecycleService : IResourceAllocationLifecycleService
{
    private const string FlowTypeCode = "resourceallocationlifecycle";
    private const string ModuleName = "resourceallocationlifecycle";
    private const string SubModuleName = "ResourceAllocationLifecycle";
    private const string RequestTable = "resourceallocationrequests";

    private const string RequestTypeDeactivate = "Deactivate";
    private const string RequestTypeReassign = "Reassign";
    private const string RequestTypeHandover = "Handover";
    private const string RequestTypeTransferContinuity = "TransferContinuity";
    private const string RequestTypeOffboardingContinuity = "OffboardingContinuity";

    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly IProjectContextService _projectContextService;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    private readonly IResourceAllocationLifecycleNotificationService _notificationService;
    private readonly ILogger<ResourceAllocationLifecycleService> _logger;

    public ResourceAllocationLifecycleService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IOnlineUserActionRightsService rightsService,
        IProjectContextService projectContextService,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService,
        IResourceAllocationLifecycleNotificationService notificationService,
        ILogger<ResourceAllocationLifecycleService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _pendingApprovalService = pendingApprovalService ?? throw new ArgumentNullException(nameof(pendingApprovalService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<AllocationSnapshot>> GetActiveAllocationsForTaskAsync(
        int projectCode,
        int taskId,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.View,
            "You do not have rights to view allocation lifecycle details.",
            cancellationToken);

        const string sql = """
            SELECT
                a.id AS AssignmentId,
                a.projectcode AS ProjectCode,
                a.taskid AS TaskId,
                COALESCE(t.name, '') AS TaskName,
                a.resourceid AS ResourceId,
                COALESCE(r.resourcename, CONCAT('Resource ', a.resourceid)) AS ResourceName,
                COALESCE(a.unit, 0) AS Unit,
                COALESCE(a.isactive, 1) AS IsActive,
                COALESCE(a.allocationstatus, 'Active') AS AllocationStatus,
                a.allocationrequestno AS AllocationRequestNo,
                COALESCE(t.status, '') AS TaskStatus,
                CAST(COALESCE(t.progress, '0') AS DECIMAL(18,2)) AS TaskProgress,
                CAST(COALESCE(t.work, '0') AS DECIMAL(18,2)) AS TaskWork,
                t.startdate AS TaskStartDate,
                t.enddate AS TaskEndDate,
                CAST(COALESCE(t.duration, '0') AS DECIMAL(18,2)) AS TaskDuration
            FROM assignments a
            INNER JOIN tasks t
                ON t.id = a.taskid
               AND t.projectid = a.projectcode
            LEFT JOIN resources r
                ON r.resourceid = a.resourceid
            WHERE a.projectcode = @ProjectCode
              AND a.taskid = @TaskId
              AND COALESCE(a.isactive, 1) = 1
            ORDER BY COALESCE(r.resourcename, ''), a.resourceid;
            """;

        var rows = await _db.QueryAsync<AllocationSnapshot>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<AllocationResourceOption>> GetReplacementResourceOptionsAsync(
        int projectCode,
        int currentResourceId,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Create,
            "You do not have rights to reassign allocations.",
            cancellationToken);

        const string sql = """
            SELECT
                r.resourceid AS ResourceId,
                COALESCE(r.resourcename, CONCAT('Resource ', r.resourceid)) AS ResourceName,
                COALESCE(r.projectcode, '') AS ProjectCode,
                COALESCE(r.resourcestatus, '') AS ResourceStatus,
                COALESCE(r.resourceavailability, '') AS ResourceAvailability
            FROM resources r
            WHERE r.resourceid <> @CurrentResourceId
              AND COALESCE(r.resourcestatus, '') NOT IN ('Offboarded', 'Inactive')
              AND COALESCE(r.resourceavailability, '') NOT IN ('Unavailable')
              AND (
                    r.projectcode = @ProjectCode
                    OR r.projectcode IS NULL
                    OR TRIM(r.projectcode) = ''
                  )
            ORDER BY r.resourcename;
            """;

        var rows = await _db.QueryAsync<AllocationResourceOption>(
            sql,
            new
            {
                ProjectCode = projectCode.ToString(),
                CurrentResourceId = currentResourceId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<AllocationLifecycleResult> SubmitDeactivateAllocationAsync(
        AllocationLifecycleSubmitRequest request,
        CancellationToken cancellationToken = default)
    {
        request.RequestType = RequestTypeDeactivate;
        request.NewResourceId = null;
        request.NewUnit = null;

        return await SubmitAsync(request, cancellationToken);
    }

    public async Task<AllocationLifecycleResult> SubmitReassignAllocationAsync(
        AllocationLifecycleSubmitRequest request,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(request.RequestType) ||
            string.Equals(request.RequestType, RequestTypeDeactivate, StringComparison.OrdinalIgnoreCase))
        {
            request.RequestType = RequestTypeReassign;
        }

        return await SubmitAsync(request, cancellationToken);
    }

    public async Task<IReadOnlyList<AllocationRequestRow>> GetPendingRequestsForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canApprove = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            ModuleName,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canApprove)
            return Array.Empty<AllocationRequestRow>();

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        const string sql = """
            SELECT
                ar.requestno AS RequestNo,
                ar.requesttype AS RequestType,
                ar.projectcode AS ProjectCode,
                ar.taskid AS TaskId,
                COALESCE(ar.taskname, '') AS TaskName,
                ar.resourceid AS ResourceId,
                COALESCE(ar.resourcename, '') AS ResourceName,
                ar.currentunit AS CurrentUnit,
                ar.newresourceid AS NewResourceId,
                COALESCE(ar.newresourcename, '') AS NewResourceName,
                ar.newunit AS NewUnit,
                COALESCE(ar.oldallocationstatus, '') AS OldAllocationStatus,
                COALESCE(ar.taskstatusatrequest, '') AS TaskStatusAtRequest,
                ar.taskprogressatrequest AS TaskProgressAtRequest,
                ar.taskworkatrequest AS TaskWorkAtRequest,
                COALESCE(ar.continuitymode, '') AS ContinuityMode,
                COALESCE(ar.requireshandover, 0) AS RequiresHandover,
                COALESCE(ar.workflowcode, '') AS WorkflowCode,
                COALESCE(pa.rolecode, '') AS CurrentRoleCode,
                COALESCE(ar.status, '') AS Status,
                COALESCE(ar.reason, '') AS Reason,
                COALESCE(ar.remarks, '') AS Remarks,
                COALESCE(ar.requestedbyuserid, '') AS RequestedByUserId,
                COALESCE(ar.requestedbyname, '') AS RequestedByName,
                ar.requestedatutc AS RequestedAtUtc
            FROM pendingapproval pa
            INNER JOIN resourceallocationrequests ar
                ON ar.requestno = pa.refno
               AND ar.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND ar.status = 'Pending'
            ORDER BY ar.requestedatutc DESC, ar.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<AllocationRequestRow>(
            sql,
            new
            {
                Module = ModuleName,
                SubModule = SubModuleName,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<AllocationRequestRow>> GetRequestsAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.View,
            "You do not have rights to view allocation lifecycle requests.",
            cancellationToken);

        var projectContext =
            await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<AllocationRequestRow>();

        var sql = """
        SELECT
            requestno AS RequestNo,
            requesttype AS RequestType,
            projectcode AS ProjectCode,
            taskid AS TaskId,
            COALESCE(taskname, '') AS TaskName,
            resourceid AS ResourceId,
            COALESCE(resourcename, '') AS ResourceName,
            currentunit AS CurrentUnit,
            newresourceid AS NewResourceId,
            COALESCE(newresourcename, '') AS NewResourceName,
            newunit AS NewUnit,
            COALESCE(oldallocationstatus, '') AS OldAllocationStatus,
            COALESCE(taskstatusatrequest, '') AS TaskStatusAtRequest,
            taskprogressatrequest AS TaskProgressAtRequest,
            taskworkatrequest AS TaskWorkAtRequest,
            COALESCE(continuitymode, '') AS ContinuityMode,
            COALESCE(requireshandover, 0) AS RequiresHandover,
            COALESCE(workflowcode, '') AS WorkflowCode,
            '' AS CurrentRoleCode,
            COALESCE(status, '') AS Status,
            COALESCE(reason, '') AS Reason,
            COALESCE(remarks, '') AS Remarks,
            COALESCE(requestedbyuserid, '') AS RequestedByUserId,
            COALESCE(requestedbyname, '') AS RequestedByName,
            requestedatutc AS RequestedAtUtc
        FROM resourceallocationrequests
        """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += "\nWHERE projectcode = @ProjectCode\n";

            parameters = new
            {
                ProjectCode = projectContext.ProjectId
            };
        }

        sql += "\nORDER BY requestedatutc DESC, autonumber DESC;";

        var rows = await _db.QueryAsync<AllocationRequestRow>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<AllocationRequestRow?> GetReviewAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        NormalizeRequired(requestNo, nameof(requestNo));

        const string sql = """
            SELECT
                requestno AS RequestNo,
                requesttype AS RequestType,
                projectcode AS ProjectCode,
                taskid AS TaskId,
                COALESCE(taskname, '') AS TaskName,
                resourceid AS ResourceId,
                COALESCE(resourcename, '') AS ResourceName,
                currentunit AS CurrentUnit,
                newresourceid AS NewResourceId,
                COALESCE(newresourcename, '') AS NewResourceName,
                newunit AS NewUnit,
                COALESCE(oldallocationstatus, '') AS OldAllocationStatus,
                COALESCE(taskstatusatrequest, '') AS TaskStatusAtRequest,
                taskprogressatrequest AS TaskProgressAtRequest,
                taskworkatrequest AS TaskWorkAtRequest,
                COALESCE(continuitymode, '') AS ContinuityMode,
                COALESCE(requireshandover, 0) AS RequiresHandover,
                COALESCE(workflowcode, '') AS WorkflowCode,
                '' AS CurrentRoleCode,
                COALESCE(status, '') AS Status,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks,
                COALESCE(requestedbyuserid, '') AS RequestedByUserId,
                COALESCE(requestedbyname, '') AS RequestedByName,
                requestedatutc AS RequestedAtUtc
            FROM resourceallocationrequests
            WHERE requestno = @RequestNo
              AND resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<AllocationRequestRow?>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    public async Task ApproveAsync(
        AllocationLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.RequestNo))
            throw new ArgumentException("Request number is required.", nameof(decision.RequestNo));

        if (decision.ResourceId <= 0)
            throw new ArgumentException("Resource ID is required.", nameof(decision.ResourceId));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Approve,
            "You do not have rights to approve allocation lifecycle requests.",
            cancellationToken);

        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var request = await GetReviewAsync(
            decision.RequestNo,
            decision.ResourceId,
            cancellationToken);

        if (request is null)
            throw new InvalidOperationException("Allocation lifecycle request could not be found.");

        var level = await _workflowService.GetRoleLevelAsync(
            pending.WorkflowCode,
            currentRoleCode);

        var nextRoleCode = await _workflowService.GetNextRoleAsync(
            pending.WorkflowCode,
            currentRoleCode);

        await MarkApprovalLevelAsync(
            decision.RequestNo,
            decision.ResourceId,
            level,
            "1",
            cancellationToken);

        await InsertWorkflowTrailAsync(
            decision.RequestNo,
            decision.ResourceId,
            pending.WorkflowCode,
            currentUser.UserId,
            action: "1",
            level,
            roleCode: currentRoleCode,
            comment: decision.Comment,
            cancellationToken);

        await _pendingApprovalService.MoveAsync(
            decision.RequestNo,
            ModuleName,
            pending.WorkflowCode,
            currentRoleCode,
            nextRoleCode,
            pending.SenderCode ?? currentUser.UserId,
            decision.ResourceId,
            SubModuleName);

        if (string.IsNullOrWhiteSpace(nextRoleCode))
        {
            await FinalizeApprovedRequestAsync(
                request,
                currentUser.UserId,
                cancellationToken);

            await UpdateRequestStatusAsync(
                decision.RequestNo,
                decision.ResourceId,
                "Approved",
                currentUser.UserId,
                "approved",
                null,
                cancellationToken);

            await _notificationService.NotifyRequesterApprovedAsync(
                decision.RequestNo,
                decision.ResourceId,
                cancellationToken);

            await _notificationService.NotifyOldResourceClosedAsync(
                decision.RequestNo,
                decision.ResourceId,
                cancellationToken);

            if (request.NewResourceId.HasValue)
            {
                await _notificationService.NotifyNewResourceAssignedAsync(
                    decision.RequestNo,
                    request.NewResourceId.Value,
                    cancellationToken);
            }
        }
        else
        {
            await UpdateRequestStatusAsync(
                decision.RequestNo,
                decision.ResourceId,
                "Pending",
                null,
                null,
                null,
                cancellationToken);

            await _notificationService.NotifyApproverAsync(
                nextRoleCode,
                decision.RequestNo,
                decision.ResourceId,
                pending.WorkflowCode,
                cancellationToken);
        }

        _logger.LogInformation(
            "Allocation lifecycle request approved. RequestNo: {RequestNo}, ResourceId: {ResourceId}, RoleCode: {RoleCode}, NextRole: {NextRole}",
            decision.RequestNo,
            decision.ResourceId,
            currentRoleCode,
            nextRoleCode ?? "FINAL");
    }

    public async Task RejectAsync(
        AllocationLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.Comment))
            throw new ArgumentException("A rejection comment is required.", nameof(decision.Comment));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Approve,
            "You do not have rights to reject allocation lifecycle requests.",
            cancellationToken);

        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var level = await _workflowService.GetRoleLevelAsync(
            pending.WorkflowCode,
            currentRoleCode);

        await MarkApprovalLevelAsync(
            decision.RequestNo,
            decision.ResourceId,
            level,
            "2",
            cancellationToken);

        await InsertWorkflowTrailAsync(
            decision.RequestNo,
            decision.ResourceId,
            pending.WorkflowCode,
            currentUser.UserId,
            action: "2",
            level,
            roleCode: currentRoleCode,
            comment: decision.Comment,
            cancellationToken);

        await _pendingApprovalService.MoveAsync(
            decision.RequestNo,
            ModuleName,
            pending.WorkflowCode,
            currentRoleCode,
            nextRoleCode: null,
            pending.SenderCode ?? currentUser.UserId,
            decision.ResourceId,
            SubModuleName);

        await UpdateRequestStatusAsync(
            decision.RequestNo,
            decision.ResourceId,
            "Rejected",
            currentUser.UserId,
            "rejected",
            decision.Comment,
            cancellationToken);

        await ClearPendingMarkerOnAssignmentAsync(
            decision.RequestNo,
            cancellationToken);

        await _notificationService.NotifyRequesterRejectedAsync(
            decision.RequestNo,
            decision.ResourceId,
            decision.Comment,
            cancellationToken);

        _logger.LogInformation(
            "Allocation lifecycle request rejected. RequestNo: {RequestNo}, ResourceId: {ResourceId}, RoleCode: {RoleCode}",
            decision.RequestNo,
            decision.ResourceId,
            currentRoleCode);
    }

    public async Task<IReadOnlyList<AllocationHistoryRow>> GetHistoryAsync(
        int projectCode,
        int? taskId = null,
        int? resourceId = null,
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.View,
            "You do not have rights to view allocation history.",
            cancellationToken);

        var conditions = new List<string>
        {
            "projectcode = @ProjectCode"
        };

        var parameters = new Dictionary<string, object?>
        {
            ["ProjectCode"] = projectCode.ToString()
        };

        if (taskId.HasValue)
        {
            conditions.Add("taskid = @TaskId");
            parameters["TaskId"] = taskId.Value.ToString();
        }

        if (resourceId.HasValue)
        {
            conditions.Add("(oldresourceid = @ResourceId OR newresourceid = @ResourceId)");
            parameters["ResourceId"] = resourceId.Value;
        }

        var sql = $"""
            SELECT
                historyid AS HistoryId,
                COALESCE(requestno, '') AS RequestNo,
                COALESCE(actiontype, '') AS ActionType,
                COALESCE(projectcode, '') AS ProjectCode,
                COALESCE(taskid, '') AS TaskId,
                COALESCE(taskname, '') AS TaskName,
                oldresourceid AS OldResourceId,
                COALESCE(oldresourcename, '') AS OldResourceName,
                oldunit AS OldUnit,
                COALESCE(oldallocationstatus, '') AS OldAllocationStatus,
                newresourceid AS NewResourceId,
                COALESCE(newresourcename, '') AS NewResourceName,
                newunit AS NewUnit,
                COALESCE(newallocationstatus, '') AS NewAllocationStatus,
                COALESCE(taskstatusatclosure, '') AS TaskStatusAtClosure,
                taskprogressatclosure AS TaskProgressAtClosure,
                taskworkatclosure AS TaskWorkAtClosure,
                COALESCE(continuitymode, '') AS ContinuityMode,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks,
                COALESCE(actionbyuserid, '') AS ActionByUserId,
                COALESCE(actionbyname, '') AS ActionByName,
                actionatutc AS ActionAtUtc
            FROM resourceallocationhistory
            WHERE {string.Join(" AND ", conditions)}
            ORDER BY actionatutc DESC, historyid DESC;
            """;

        var rows = await _db.QueryAsync<AllocationHistoryRow>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<AllocationLifecycleResult> SubmitAsync(
        AllocationLifecycleSubmitRequest request,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ProjectCode <= 0)
            return AllocationLifecycleResult.Failed("Project is required.");

        if (request.TaskId <= 0)
            return AllocationLifecycleResult.Failed("Task is required.");

        if (request.ResourceId <= 0)
            return AllocationLifecycleResult.Failed("Resource is required.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            return AllocationLifecycleResult.Failed("Reason is required.");

        request.RequestType = NormalizeRequestType(request.RequestType);
        request.ContinuityMode = NormalizeContinuityMode(request.ContinuityMode);

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            UserAccessRight.Create,
            "You do not have rights to submit allocation lifecycle requests.",
            cancellationToken);

        var allocation = await LoadActiveAllocationAsync(
            request.ProjectCode,
            request.TaskId,
            request.ResourceId,
            cancellationToken);

        if (allocation is null)
            return AllocationLifecycleResult.Failed("Active allocation could not be found.");

        if (!string.IsNullOrWhiteSpace(allocation.AllocationRequestNo))
            return AllocationLifecycleResult.Failed("This allocation already has a pending lifecycle request.");

        if (await HasPendingRequestAsync(request.ProjectCode, request.TaskId, request.ResourceId, cancellationToken))
            return AllocationLifecycleResult.Failed("This allocation already has a pending request.");

        if (string.Equals(request.RequestType, RequestTypeDeactivate, StringComparison.OrdinalIgnoreCase) &&
            allocation.HasStarted)
        {
            return AllocationLifecycleResult.Failed(
                "This task has already started. Use reassignment/handover instead of deactivating the allocation.");
        }

        AllocationResourceOption? newResource = null;

        if (IsReassignmentRequest(request.RequestType))
        {
            if (!request.NewResourceId.HasValue || request.NewResourceId.Value <= 0)
                return AllocationLifecycleResult.Failed("Select the replacement resource.");

            if (request.NewResourceId.Value == request.ResourceId)
                return AllocationLifecycleResult.Failed("The replacement resource cannot be the same as the current resource.");

            newResource = await LoadReplacementResourceAsync(
                request.ProjectCode,
                request.NewResourceId.Value,
                cancellationToken);

            if (newResource is null)
                return AllocationLifecycleResult.Failed("Selected replacement resource is not available for this project.");

            if (await HasActiveAssignmentAsync(
                    request.ProjectCode,
                    request.TaskId,
                    request.NewResourceId.Value,
                    cancellationToken))
            {
                return AllocationLifecycleResult.Failed("The replacement resource is already assigned to this task.");
            }
        }

        var workflow = await _workflowService.GetActiveWorkflowAsync(FlowTypeCode);

        if (workflow is null)
            return AllocationLifecycleResult.Failed("No active workflow has been configured for allocation lifecycle.");

        if (string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
            return AllocationLifecycleResult.Failed("The allocation lifecycle workflow has no first approval role.");

        var requesterName = await GetUserDisplayNameAsync(currentUser.UserId, cancellationToken);
        var requestNo = await GenerateRequestNoAsync(cancellationToken);

        var requiresHandover = allocation.HasStarted && IsReassignmentRequest(request.RequestType);

        const string insertSql = """
            INSERT INTO resourceallocationrequests
            (
                requestno,
                requesttype,
                projectcode,
                taskid,
                taskname,
                resourceid,
                resourcename,
                currentunit,
                newresourceid,
                newresourcename,
                newunit,
                oldallocationstatus,
                taskstatusatrequest,
                taskprogressatrequest,
                taskworkatrequest,
                continuitymode,
                requireshandover,
                workflowcode,
                status,
                reason,
                remarks,
                requestedbyuserid,
                requestedbyname,
                requestedatutc
            )
            VALUES
            (
                @RequestNo,
                @RequestType,
                @ProjectCode,
                @TaskId,
                @TaskName,
                @ResourceId,
                @ResourceName,
                @CurrentUnit,
                @NewResourceId,
                @NewResourceName,
                @NewUnit,
                @OldAllocationStatus,
                @TaskStatusAtRequest,
                @TaskProgressAtRequest,
                @TaskWorkAtRequest,
                @ContinuityMode,
                @RequiresHandover,
                @WorkflowCode,
                'Pending',
                @Reason,
                @Remarks,
                @RequestedByUserId,
                @RequestedByName,
                UTC_TIMESTAMP()
            );
            """;

        await _db.ExecuteAsync(
            insertSql,
            new
            {
                RequestNo = requestNo,
                request.RequestType,
                ProjectCode = request.ProjectCode.ToString(),
                TaskId = request.TaskId.ToString(),
                allocation.TaskName,
                request.ResourceId,
                allocation.ResourceName,
                CurrentUnit = allocation.Unit,
                NewResourceId = request.NewResourceId,
                NewResourceName = newResource?.ResourceName,
                NewUnit = request.NewUnit ?? allocation.Unit,
                OldAllocationStatus = allocation.AllocationStatus,
                TaskStatusAtRequest = allocation.TaskStatus,
                TaskProgressAtRequest = allocation.TaskProgress,
                TaskWorkAtRequest = allocation.TaskWork,
                request.ContinuityMode,
                RequiresHandover = requiresHandover,
                WorkflowCode = workflow.WorkflowCode,
                Reason = request.Reason.Trim(),
                Remarks = NormalizeOptional(request.Remarks),
                RequestedByUserId = currentUser.UserId,
                RequestedByName = requesterName
            },
            cancellationToken: cancellationToken);

        await MarkAllocationPendingAsync(
            request.ProjectCode,
            request.TaskId,
            request.ResourceId,
            requestNo,
            GetPendingAllocationStatus(request.RequestType),
            cancellationToken);

        await _pendingApprovalService.AddAsync(new PendingApprovalModel
        {
            Module = ModuleName,
            SubModule = SubModuleName,
            RefNo = requestNo,
            ResourceId = request.ResourceId,
            RoleCode = workflow.FirstRoleCode,
            WorkflowCode = workflow.WorkflowCode,
            SenderCode = currentUser.UserId
        });

        await _notificationService.NotifyApproverAsync(
            workflow.FirstRoleCode,
            requestNo,
            request.ResourceId,
            workflow.WorkflowCode,
            cancellationToken);

        await InsertWorkflowTrailAsync(
            requestNo,
            request.ResourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            action: "0",
            level: 0,
            roleCode: currentUser.UserId,
            comment: request.Remarks ?? request.Reason,
            cancellationToken);

        _logger.LogInformation(
            "Allocation lifecycle request submitted. RequestNo: {RequestNo}, Type: {RequestType}, Project: {ProjectCode}, Task: {TaskId}, Resource: {ResourceId}",
            requestNo,
            request.RequestType,
            request.ProjectCode,
            request.TaskId,
            request.ResourceId);

        return AllocationLifecycleResult.Success(
            requestNo,
            workflow.WorkflowCode,
            "Allocation lifecycle request submitted successfully.");
    }

    private async Task FinalizeApprovedRequestAsync(
        AllocationRequestRow request,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        if (string.Equals(request.RequestType, RequestTypeDeactivate, StringComparison.OrdinalIgnoreCase))
        {
            await FinalizeDeactivationAsync(request, approvedByUserId, cancellationToken);
            return;
        }

        if (request.IsReassignment)
        {
            await FinalizeReassignmentAsync(request, approvedByUserId, cancellationToken);
            return;
        }

        throw new InvalidOperationException($"Unsupported allocation request type: {request.RequestType}");
    }

    private async Task FinalizeDeactivationAsync(
        AllocationRequestRow request,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        var taskSnapshot = await LoadTaskSnapshotAsync(
            int.Parse(request.ProjectCode),
            int.Parse(request.TaskId),
            cancellationToken);

        const string updateSql = """
            UPDATE assignments
            SET
                isactive = 0,
                allocationstatus = 'Deactivated',
                deactivatedatutc = UTC_TIMESTAMP(),
                deactivatedbyuserid = @ApprovedByUserId,
                deactivationreason = @Reason,
                closedatutc = UTC_TIMESTAMP(),
                closedbyuserid = @ApprovedByUserId,
                closurereason = @Reason,
                allocationrequestno = NULL
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND resourceid = @ResourceId
              AND COALESCE(isactive, 1) = 1;
            """;

        await _db.ExecuteAsync(
            updateSql,
            new
            {
                ApprovedByUserId = approvedByUserId,
                request.Reason,
                request.ProjectCode,
                request.TaskId,
                request.ResourceId
            },
            cancellationToken: cancellationToken);

        await InsertHistoryAsync(
            request,
            "Deactivated",
            approvedByUserId,
            taskSnapshot,
            cancellationToken);
    }

    private async Task FinalizeReassignmentAsync(
        AllocationRequestRow request,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        if (!request.NewResourceId.HasValue)
            throw new InvalidOperationException("Replacement resource is required.");

        var taskSnapshot = await LoadTaskSnapshotAsync(
            int.Parse(request.ProjectCode),
            int.Parse(request.TaskId),
            cancellationToken);

        const string closeOldSql = """
            UPDATE assignments
            SET
                isactive = 0,
                allocationstatus = 'Reassigned',
                reassignedtoresourceid = @NewResourceId,
                closedatutc = UTC_TIMESTAMP(),
                closedbyuserid = @ApprovedByUserId,
                closurereason = @Reason,
                allocationrequestno = NULL
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND resourceid = @OldResourceId
              AND COALESCE(isactive, 1) = 1;
            """;

        await _db.ExecuteAsync(
            closeOldSql,
            new
            {
                request.NewResourceId,
                ApprovedByUserId = approvedByUserId,
                request.Reason,
                request.ProjectCode,
                request.TaskId,
                OldResourceId = request.ResourceId
            },
            cancellationToken: cancellationToken);

        var nextAssignmentId = await GetNextAssignmentIdAsync(cancellationToken);

        const string insertNewSql = """
            INSERT INTO assignments
            (
                projectcode,
                id,
                taskid,
                resourceid,
                unit,
                isactive,
                allocationstatus,
                reassignedfromresourceid
            )
            VALUES
            (
                @ProjectCode,
                @Id,
                @TaskId,
                @ResourceId,
                @Unit,
                1,
                'Active',
                @ReassignedFromResourceId
            );
            """;

        await _db.ExecuteAsync(
            insertNewSql,
            new
            {
                ProjectCode = request.ProjectCode,
                Id = nextAssignmentId,
                TaskId = request.TaskId,
                ResourceId = request.NewResourceId.Value,
                Unit = request.NewUnit ?? request.CurrentUnit,
                ReassignedFromResourceId = request.ResourceId
            },
            cancellationToken: cancellationToken);

        await InsertHistoryAsync(
            request,
            request.RequiresHandover ? "Handover" : "Reassigned",
            approvedByUserId,
            taskSnapshot,
            cancellationToken);
    }

    private async Task<AllocationSnapshot?> LoadActiveAllocationAsync(
        int projectCode,
        int taskId,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                a.id AS AssignmentId,
                a.projectcode AS ProjectCode,
                a.taskid AS TaskId,
                COALESCE(t.name, '') AS TaskName,
                a.resourceid AS ResourceId,
                COALESCE(r.resourcename, CONCAT('Resource ', a.resourceid)) AS ResourceName,
                COALESCE(a.unit, 0) AS Unit,
                COALESCE(a.isactive, 1) AS IsActive,
                COALESCE(a.allocationstatus, 'Active') AS AllocationStatus,
                a.allocationrequestno AS AllocationRequestNo,
                COALESCE(t.status, '') AS TaskStatus,
                CAST(COALESCE(t.progress, '0') AS DECIMAL(18,2)) AS TaskProgress,
                CAST(COALESCE(t.work, '0') AS DECIMAL(18,2)) AS TaskWork,
                t.startdate AS TaskStartDate,
                t.enddate AS TaskEndDate,
                CAST(COALESCE(t.duration, '0') AS DECIMAL(18,2)) AS TaskDuration
            FROM assignments a
            INNER JOIN tasks t
                ON t.id = a.taskid
               AND t.projectid = a.projectcode
            LEFT JOIN resources r
                ON r.resourceid = a.resourceid
            WHERE a.projectcode = @ProjectCode
              AND a.taskid = @TaskId
              AND a.resourceid = @ResourceId
              AND COALESCE(a.isactive, 1) = 1
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<AllocationSnapshot?>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task<TaskSnapshot?> LoadTaskSnapshotAsync(
        int projectCode,
        int taskId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                id AS TaskId,
                projectid AS ProjectCode,
                COALESCE(name, '') AS TaskName,
                COALESCE(status, '') AS TaskStatus,
                CAST(COALESCE(progress, '0') AS DECIMAL(18,2)) AS TaskProgress,
                CAST(COALESCE(work, '0') AS DECIMAL(18,2)) AS TaskWork
            FROM tasks
            WHERE projectid = @ProjectCode
              AND id = @TaskId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<TaskSnapshot?>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId
            },
            cancellationToken: cancellationToken);
    }

    private async Task<AllocationResourceOption?> LoadReplacementResourceAsync(
        int projectCode,
        int newResourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                resourceid AS ResourceId,
                COALESCE(resourcename, CONCAT('Resource ', resourceid)) AS ResourceName,
                COALESCE(projectcode, '') AS ProjectCode,
                COALESCE(resourcestatus, '') AS ResourceStatus,
                COALESCE(resourceavailability, '') AS ResourceAvailability
            FROM resources
            WHERE resourceid = @ResourceId
              AND COALESCE(resourcestatus, '') NOT IN ('Offboarded', 'Inactive')
              AND COALESCE(resourceavailability, '') NOT IN ('Unavailable')
              AND (
                    projectcode = @ProjectCode
                    OR projectcode IS NULL
                    OR TRIM(projectcode) = ''
                  )
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<AllocationResourceOption?>(
            sql,
            new
            {
                ResourceId = newResourceId,
                ProjectCode = projectCode.ToString()
            },
            cancellationToken: cancellationToken);
    }

    private async Task<bool> HasActiveAssignmentAsync(
        int projectCode,
        int taskId,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM assignments
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND resourceid = @ResourceId
              AND COALESCE(isactive, 1) = 1;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectCode = projectCode,
                TaskId = taskId,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    private async Task<bool> HasPendingRequestAsync(
        int projectCode,
        int taskId,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM resourceallocationrequests
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND resourceid = @ResourceId
              AND status = 'Pending';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                ProjectCode = projectCode.ToString(),
                TaskId = taskId.ToString(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    private async Task MarkAllocationPendingAsync(
        int projectCode,
        int taskId,
        int resourceId,
        string requestNo,
        string pendingStatus,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE assignments
            SET
                allocationstatus = @PendingStatus,
                allocationrequestno = @RequestNo
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND resourceid = @ResourceId
              AND COALESCE(isactive, 1) = 1;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                PendingStatus = pendingStatus,
                RequestNo = requestNo,
                ProjectCode = projectCode,
                TaskId = taskId,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task ClearPendingMarkerOnAssignmentAsync(
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE assignments
            SET
                allocationstatus = 'Active',
                allocationrequestno = NULL
            WHERE allocationrequestno = @RequestNo
              AND COALESCE(isactive, 1) = 1;
            """;

        await _db.ExecuteAsync(
            sql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);
    }

    private async Task InsertHistoryAsync(
        AllocationRequestRow request,
        string actionType,
        string actionByUserId,
        TaskSnapshot? taskSnapshot,
        CancellationToken cancellationToken)
    {
        var actionByName = await GetUserDisplayNameAsync(actionByUserId, cancellationToken);

        const string sql = """
            INSERT INTO resourceallocationhistory
            (
                requestno,
                actiontype,
                projectcode,
                taskid,
                taskname,
                oldresourceid,
                oldresourcename,
                oldunit,
                oldallocationstatus,
                newresourceid,
                newresourcename,
                newunit,
                newallocationstatus,
                taskstatusatclosure,
                taskprogressatclosure,
                taskworkatclosure,
                continuitymode,
                reason,
                remarks,
                actionbyuserid,
                actionbyname,
                actionatutc
            )
            VALUES
            (
                @RequestNo,
                @ActionType,
                @ProjectCode,
                @TaskId,
                @TaskName,
                @OldResourceId,
                @OldResourceName,
                @OldUnit,
                @OldAllocationStatus,
                @NewResourceId,
                @NewResourceName,
                @NewUnit,
                @NewAllocationStatus,
                @TaskStatusAtClosure,
                @TaskProgressAtClosure,
                @TaskWorkAtClosure,
                @ContinuityMode,
                @Reason,
                @Remarks,
                @ActionByUserId,
                @ActionByName,
                UTC_TIMESTAMP()
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                request.RequestNo,
                ActionType = actionType,
                request.ProjectCode,
                request.TaskId,
                request.TaskName,
                OldResourceId = request.ResourceId,
                OldResourceName = request.ResourceName,
                OldUnit = request.CurrentUnit,
                OldAllocationStatus = request.OldAllocationStatus,
                request.NewResourceId,
                request.NewResourceName,
                request.NewUnit,
                NewAllocationStatus = request.NewResourceId.HasValue ? "Active" : null,
                TaskStatusAtClosure = taskSnapshot?.TaskStatus ?? request.TaskStatusAtRequest,
                TaskProgressAtClosure = taskSnapshot?.TaskProgress ?? request.TaskProgressAtRequest,
                TaskWorkAtClosure = taskSnapshot?.TaskWork ?? request.TaskWorkAtRequest,
                request.ContinuityMode,
                request.Reason,
                request.Remarks,
                ActionByUserId = actionByUserId,
                ActionByName = actionByName
            },
            cancellationToken: cancellationToken);
    }

    private async Task MarkApprovalLevelAsync(
        string requestNo,
        int resourceId,
        int level,
        string value,
        CancellationToken cancellationToken)
    {
        if (level is < 1 or > 5)
            throw new InvalidOperationException("Invalid workflow approval level.");

        var column = $"level{level}role";

        var sql = $"""
            UPDATE resourceallocationrequests
            SET {column} = @Value
            WHERE requestno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Value = value,
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task UpdateRequestStatusAsync(
        string requestNo,
        int resourceId,
        string status,
        string? userId,
        string? action,
        string? reason,
        CancellationToken cancellationToken)
    {
        string sql;

        if (string.Equals(action, "approved", StringComparison.OrdinalIgnoreCase))
        {
            sql = """
                UPDATE resourceallocationrequests
                SET
                    status = @Status,
                    approvedbyuserid = @UserId,
                    approvedbyname = @UserName,
                    approvedatutc = UTC_TIMESTAMP()
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }
        else if (string.Equals(action, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            sql = """
                UPDATE resourceallocationrequests
                SET
                    status = @Status,
                    rejectedbyuserid = @UserId,
                    rejectedbyname = @UserName,
                    rejectedatutc = UTC_TIMESTAMP(),
                    rejectionreason = @Reason
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }
        else
        {
            sql = """
                UPDATE resourceallocationrequests
                SET status = @Status
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }

        var userName = string.IsNullOrWhiteSpace(userId)
            ? null
            : await GetUserDisplayNameAsync(userId, cancellationToken);

        await _db.ExecuteAsync(
            sql,
            new
            {
                Status = status,
                UserId = userId,
                UserName = userName,
                Reason = reason,
                RequestNo = requestNo,
                ResourceId = resourceId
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
        string roleCode,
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
                @RoleCode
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
                Comment = comment,
                Level = level,
                RoleName = roleCode,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);
    }

    private async Task<int> GetNextAssignmentIdAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(CAST(id AS UNSIGNED)), 0) + 1
            FROM assignments;
            """;

        return await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);
    }

    private async Task<string> GenerateRequestNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(autonumber), 0) + 1
            FROM resourceallocationrequests;
            """;

        var next = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        var requestNo = $"RAL{next:D6}";

        while (await RequestNoExistsAsync(requestNo, cancellationToken))
        {
            next++;
            requestNo = $"RAL{next:D6}";
        }

        return requestNo;
    }

    private async Task<bool> RequestNoExistsAsync(
        string requestNo,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM resourceallocationrequests
            WHERE requestno = @RequestNo;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { RequestNo = requestNo },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    private async Task<string> GetUserDisplayNameAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(NULLIF(TRIM(fullname), ''), username, userid, @UserId)
            FROM users
            WHERE userid = @UserId
               OR username = @UserId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { UserId = userId },
            cancellationToken: cancellationToken) ?? userId;
    }

    private async Task<AllocationCurrentUser> GetRequiredCurrentUserAsync(CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("You must be logged in.");

        if (string.IsNullOrWhiteSpace(currentUser.UserId))
            throw new UnauthorizedAccessException("The current user ID could not be resolved.");

        return new AllocationCurrentUser
        {
            UserId = currentUser.UserId.Trim()
        };
    }

    private sealed class AllocationCurrentUser
    {
        public string UserId { get; init; } = string.Empty;
    }
    private async Task EnsureRightAsync(
        string userId,
        UserAccessRight right,
        string message,
        CancellationToken cancellationToken)
    {
        var allowed = await _rightsService.HasPermissionAsync(
            userId,
            ModuleName,
            right,
            cancellationToken);

        if (!allowed)
            throw new UnauthorizedAccessException(message);
    }

    private static string NormalizeRequestType(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return RequestTypeDeactivate;

        value = value.Trim();

        return value.ToLowerInvariant() switch
        {
            "deactivate" => RequestTypeDeactivate,
            "reassign" => RequestTypeReassign,
            "handover" => RequestTypeHandover,
            "transfercontinuity" => RequestTypeTransferContinuity,
            "offboardingcontinuity" => RequestTypeOffboardingContinuity,
            _ => throw new InvalidOperationException($"Unsupported request type: {value}")
        };
    }

    private static string NormalizeContinuityMode(string value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "Normal"
            : value.Trim();
    }

    private static string GetPendingAllocationStatus(string requestType)
    {
        return IsReassignmentRequest(requestType)
            ? "Pending Reassignment"
            : "Pending Deactivation";
    }

    private static bool IsReassignmentRequest(string requestType)
    {
        return string.Equals(requestType, RequestTypeReassign, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(requestType, RequestTypeHandover, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(requestType, RequestTypeTransferContinuity, StringComparison.OrdinalIgnoreCase) ||
               string.Equals(requestType, RequestTypeOffboardingContinuity, StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private sealed class TaskSnapshot
    {
        public int TaskId { get; set; }
        public int ProjectCode { get; set; }
        public string TaskName { get; set; } = string.Empty;
        public string TaskStatus { get; set; } = string.Empty;
        public decimal TaskProgress { get; set; }
        public decimal TaskWork { get; set; }
    }
}