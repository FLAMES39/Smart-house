using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Model;
using SmartHouse.Modules.Security.Authorization.Interfaces;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
//using SmartHouse.Modules.Security.Authorization.Scope.Interface;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public sealed class ResourceLifecycleWorkflowService : IResourceLifecycleWorkflowService
{
    private const string TransferFlowTypeCode = "resourcetransfer";
    private const string TransferModuleName = "resourcetransfer";
    private const string TransferSubModuleName = "ResourceTransfer";

    private const string OffboardingFlowTypeCode = "resourceoffboarding";
    private const string OffboardingModuleName = "resourceoffboarding";
    private const string OffboardingSubModuleName = "ResourceOffboarding";

    private const string ProjectSwitchingRightCode = "ProjectSwitching";

    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly ISecurityScopeService _securityScopeService;
    private readonly IProjectContextService _projectContextService;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    private readonly ILogger<ResourceLifecycleWorkflowService> _logger;
    private readonly IResourceLifecycleNotificationService _notificationService;
    public ResourceLifecycleWorkflowService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IOnlineUserActionRightsService rightsService,
        ISecurityScopeService securityScopeService,
        IProjectContextService projectContextService,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService,
        IResourceLifecycleNotificationService notificationService,
        ILogger<ResourceLifecycleWorkflowService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _securityScopeService = securityScopeService ?? throw new ArgumentNullException(nameof(securityScopeService));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _pendingApprovalService = pendingApprovalService ?? throw new ArgumentNullException(nameof(pendingApprovalService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ResourceLifecycleSubmissionResult> SubmitTransferAsync(
        ResourceTransferSubmitRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ResourceId <= 0)
            return ResourceLifecycleSubmissionResult.Failed("Resource is required.");

        if (!request.NewParentResourceId.HasValue &&
            string.IsNullOrWhiteSpace(request.NewProjectCode))
        {
            return ResourceLifecycleSubmissionResult.Failed("Select a new parent or a new project.");
        }

        if (string.IsNullOrWhiteSpace(request.Reason))
            return ResourceLifecycleSubmissionResult.Failed("Transfer reason is required.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.Create,
            "You do not have rights to submit resource transfer requests.",
            cancellationToken);

        var resource = await LoadResourceSnapshotAsync(request.ResourceId, cancellationToken);

        if (resource is null)
            return ResourceLifecycleSubmissionResult.Failed("Resource could not be found.");

        await EnsureResourceWithinScopeAsync(currentUser.UserId, resource, cancellationToken);
        var hasAccessAll = await _securityScopeService.CurrentUserHasAccessAllAsync(cancellationToken);
        if (IsOffboarded(resource.ResourceStatus))
            return ResourceLifecycleSubmissionResult.Failed("Offboarded resources cannot be transferred.");

        if (await HasPendingTransferAsync(request.ResourceId, cancellationToken))
            return ResourceLifecycleSubmissionResult.Failed("This resource already has a pending transfer request.");

        var workflow = await _workflowService.GetActiveWorkflowAsync(TransferFlowTypeCode);

        if (workflow is null)
            return ResourceLifecycleSubmissionResult.Failed("No active workflow has been configured for resource transfer.");

        if (string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
            return ResourceLifecycleSubmissionResult.Failed("The resource transfer workflow has no first approval role.");
        ParentUserSnapshot? newParent = null;

        if (request.NewParentResourceId.HasValue)
        {
            newParent = await LoadParentUserAsync(
                request.NewParentResourceId.Value,
                cancellationToken);

            if (newParent is null)
                return ResourceLifecycleSubmissionResult.Failed("Selected new parent could not be found.");

            if (string.Equals(newParent.UserId, request.ResourceId.ToString(), StringComparison.OrdinalIgnoreCase))
                return ResourceLifecycleSubmissionResult.Failed("A resource cannot report to itself.");

            if (IsOffboarded(newParent.ResourceStatus))
                return ResourceLifecycleSubmissionResult.Failed("You cannot transfer a resource under an offboarded parent.");

            if (!hasAccessAll &&
                !string.Equals(newParent.ProjectCode, resource.ProjectCode, StringComparison.OrdinalIgnoreCase))
            {
                return ResourceLifecycleSubmissionResult.Failed(
                    "You can only transfer resources to a parent within the same project.");
            }
        }

        var requestedProjectCode = request.NewProjectCode?.Trim();

        if (!hasAccessAll &&
            !string.IsNullOrWhiteSpace(requestedProjectCode) &&
            !string.Equals(requestedProjectCode, resource.ProjectCode, StringComparison.OrdinalIgnoreCase))
        {
            return ResourceLifecycleSubmissionResult.Failed(
                "You cannot transfer resources across projects.");
        }

        var newProjectCode = string.IsNullOrWhiteSpace(requestedProjectCode)
            ? resource.ProjectCode
            : requestedProjectCode;

        if (hasAccessAll &&
            string.IsNullOrWhiteSpace(requestedProjectCode) &&
            newParent is not null &&
            !string.IsNullOrWhiteSpace(newParent.ProjectCode))
        {
            newProjectCode = newParent.ProjectCode;
        }

        var newParentId = request.NewParentResourceId ?? resource.ParentResourceId;
        var newParentName = newParent?.DisplayName ?? resource.ParentResourceName;

        var requestNo = await GenerateTransferRequestNoAsync(cancellationToken);

        const string insertSql = """
            INSERT INTO resourcetransferrequests
            (
                requestno,
                resourceid,
                resourcename,
                oldparentresourceid,
                oldparentname,
                newparentresourceid,
                newparentname,
                oldprojectcode,
                newprojectcode,
                requestedbyuserid,
                workflowcode,
                status,
                reason,
                remarks
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @ResourceName,
                @OldParentResourceId,
                @OldParentName,
                @NewParentResourceId,
                @NewParentName,
                @OldProjectCode,
                @NewProjectCode,
                @RequestedByUserId,
                @WorkflowCode,
                'Pending',
                @Reason,
                @Remarks
            );
            """;

        await _db.ExecuteAsync(
            insertSql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resource.ResourceId,
                ResourceName = resource.ResourceName,
                OldParentResourceId = resource.ParentResourceId,
                OldParentName = resource.ParentResourceName,
                NewParentResourceId = newParentId,
                NewParentName = newParentName,
                OldProjectCode = resource.ProjectCode,
                NewProjectCode = newProjectCode,
                RequestedByUserId = currentUser.UserId,
                WorkflowCode = workflow.WorkflowCode,
                Reason = request.Reason.Trim(),
                Remarks = request.Remarks?.Trim()
            },
            cancellationToken: cancellationToken);

        await _pendingApprovalService.AddAsync(new PendingApprovalModel
        {
            Module = TransferModuleName,
            SubModule = TransferSubModuleName,
            RefNo = requestNo,
            ResourceId = resource.ResourceId,
            RoleCode = workflow.FirstRoleCode,
            WorkflowCode = workflow.WorkflowCode,
            SenderCode = currentUser.UserId
        });
        await _notificationService.NotifyTransferApproverAsync(
    workflow.FirstRoleCode,
    requestNo,
    resource.ResourceId,
    workflow.WorkflowCode,
    cancellationToken);
        await InsertWorkflowTrailAsync(
            requestNo,
            resource.ResourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            action: "0",
            level: 0,
            roleCode: currentUser.UserId,
            comment: request.Remarks ?? request.Reason,
            cancellationToken);

        _logger.LogInformation(
            "Resource transfer request submitted. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
            requestNo,
            resource.ResourceId,
            workflow.WorkflowCode);

        return ResourceLifecycleSubmissionResult.Success(
            requestNo,
            workflow.WorkflowCode,
            "Resource transfer request submitted successfully.");
    }

    public async Task<ResourceLifecycleSubmissionResult> SubmitOffboardingAsync(
        ResourceOffboardingSubmitRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (request.ResourceId <= 0)
            return ResourceLifecycleSubmissionResult.Failed("Resource is required.");

        if (string.IsNullOrWhiteSpace(request.Reason))
            return ResourceLifecycleSubmissionResult.Failed("Offboarding reason is required.");

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            OffboardingModuleName,
            UserAccessRight.Create,
            "You do not have rights to submit resource offboarding requests.",
            cancellationToken);

        var resource = await LoadResourceSnapshotAsync(request.ResourceId, cancellationToken);

        if (resource is null)
            return ResourceLifecycleSubmissionResult.Failed("Resource could not be found.");

        await EnsureResourceWithinScopeAsync(currentUser.UserId, resource, cancellationToken);

        if (IsOffboarded(resource.ResourceStatus))
            return ResourceLifecycleSubmissionResult.Failed("This resource is already offboarded.");

        if (await HasPendingOffboardingAsync(request.ResourceId, cancellationToken))
            return ResourceLifecycleSubmissionResult.Failed("This resource already has a pending offboarding request.");

        var workflow = await _workflowService.GetActiveWorkflowAsync(OffboardingFlowTypeCode);

        if (workflow is null)
            return ResourceLifecycleSubmissionResult.Failed("No active workflow has been configured for resource offboarding.");

        if (string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
            return ResourceLifecycleSubmissionResult.Failed("The resource offboarding workflow has no first approval role.");

        var requestNo = await GenerateOffboardingRequestNoAsync(cancellationToken);

        const string insertSql = """
            INSERT INTO resourceoffboardingrequests
            (
                requestno,
                resourceid,
                userid,
                resourcename,
                oldresourcestatus,
                oldprogressstatus,
                oldresourceavailability,
                olduseractive,
                requestedbyuserid,
                workflowcode,
                status,
                reason,
                remarks,
                deactivatelogin
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @UserId,
                @ResourceName,
                @OldResourceStatus,
                @OldProgressStatus,
                @OldResourceAvailability,
                @OldUserActive,
                @RequestedByUserId,
                @WorkflowCode,
                'Pending',
                @Reason,
                @Remarks,
                @DeactivateLogin
            );
            """;

        await _db.ExecuteAsync(
            insertSql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resource.ResourceId,
                UserId = resource.UserId,
                ResourceName = resource.ResourceName,
                OldResourceStatus = resource.ResourceStatus,
                OldProgressStatus = resource.ProgressStatus,
                OldResourceAvailability = resource.ResourceAvailability,
                OldUserActive = resource.IsUserActive,
                RequestedByUserId = currentUser.UserId,
                WorkflowCode = workflow.WorkflowCode,
                Reason = request.Reason.Trim(),
                Remarks = request.Remarks?.Trim(),
                DeactivateLogin = request.DeactivateLogin
            },
            cancellationToken: cancellationToken);

        await _pendingApprovalService.AddAsync(new PendingApprovalModel
        {
            Module = OffboardingModuleName,
            SubModule = OffboardingSubModuleName,
            RefNo = requestNo,
            ResourceId = resource.ResourceId,
            RoleCode = workflow.FirstRoleCode,
            WorkflowCode = workflow.WorkflowCode,
            SenderCode = currentUser.UserId
        });
        await _notificationService.NotifyOffboardingApproverAsync(
    workflow.FirstRoleCode,
    requestNo,
    resource.ResourceId,
    workflow.WorkflowCode,
    cancellationToken);
        await InsertWorkflowTrailAsync(
            requestNo,
            resource.ResourceId,
            workflow.WorkflowCode,
            currentUser.UserId,
            action: "0",
            level: 0,
            roleCode: currentUser.UserId,
            comment: request.Remarks ?? request.Reason,
            cancellationToken);

        _logger.LogInformation(
            "Resource offboarding request submitted. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
            requestNo,
            resource.ResourceId,
            workflow.WorkflowCode);

        return ResourceLifecycleSubmissionResult.Success(
            requestNo,
            workflow.WorkflowCode,
            "Resource offboarding request submitted successfully.");
    }

    public async Task<IReadOnlyList<ResourceTransferRequestRow>> GetPendingTransferRequestsForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canApprove = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canApprove)
            return Array.Empty<ResourceTransferRequestRow>();

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        const string sql = """
            SELECT
                tr.requestno AS RequestNo,
                tr.resourceid AS ResourceId,
                COALESCE(tr.resourcename, '') AS ResourceName,
                tr.oldparentresourceid AS OldParentResourceId,
                COALESCE(tr.oldparentname, '') AS OldParentName,
                tr.newparentresourceid AS NewParentResourceId,
                COALESCE(tr.newparentname, '') AS NewParentName,
                COALESCE(tr.oldprojectcode, '') AS OldProjectCode,
                COALESCE(tr.newprojectcode, '') AS NewProjectCode,
                COALESCE(tr.requestedbyuserid, '') AS RequestedByUserId,
                tr.requestedatutc AS RequestedAtUtc,
                COALESCE(tr.workflowcode, '') AS WorkflowCode,
                COALESCE(pa.rolecode, '') AS CurrentRoleCode,
                COALESCE(tr.status, '') AS Status,
                COALESCE(tr.reason, '') AS Reason,
                COALESCE(tr.remarks, '') AS Remarks
            FROM pendingapproval pa
            INNER JOIN resourcetransferrequests tr
                ON tr.requestno = pa.refno
               AND tr.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND tr.status = 'Pending'
            ORDER BY tr.requestedatutc DESC, tr.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ResourceTransferRequestRow>(
            sql,
            new
            {
                Module = TransferModuleName,
                SubModule = TransferSubModuleName,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);

        var scopedRows = new List<ResourceTransferRequestRow>();

        foreach (var row in rows)
        {
            var resource = await LoadResourceSnapshotAsync(row.ResourceId, cancellationToken);

            if (resource is not null &&
                await CanAccessResourceScopeAsync(currentUser.UserId, resource, cancellationToken))
            {
                scopedRows.Add(row);
            }
        }

        return scopedRows;
    }

    public async Task<IReadOnlyList<ResourceOffboardingRequestRow>> GetPendingOffboardingRequestsForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canApprove = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            OffboardingModuleName,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canApprove)
            return Array.Empty<ResourceOffboardingRequestRow>();

        var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        const string sql = """
            SELECT
                ob.requestno AS RequestNo,
                ob.resourceid AS ResourceId,
                COALESCE(ob.userid, '') AS UserId,
                COALESCE(ob.resourcename, '') AS ResourceName,
                COALESCE(ob.oldresourcestatus, '') AS OldResourceStatus,
                COALESCE(ob.oldprogressstatus, '') AS OldProgressStatus,
                COALESCE(ob.oldresourceavailability, '') AS OldResourceAvailability,
                COALESCE(ob.olduseractive, 0) AS OldUserActive,
                COALESCE(ob.requestedbyuserid, '') AS RequestedByUserId,
                ob.requestedatutc AS RequestedAtUtc,
                COALESCE(ob.workflowcode, '') AS WorkflowCode,
                COALESCE(pa.rolecode, '') AS CurrentRoleCode,
                COALESCE(ob.status, '') AS Status,
                COALESCE(ob.reason, '') AS Reason,
                COALESCE(ob.remarks, '') AS Remarks,
                COALESCE(ob.deactivatelogin, 1) AS DeactivateLogin
            FROM pendingapproval pa
            INNER JOIN resourceoffboardingrequests ob
                ON ob.requestno = pa.refno
               AND ob.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND ob.status = 'Pending'
            ORDER BY ob.requestedatutc DESC, ob.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ResourceOffboardingRequestRow>(
            sql,
            new
            {
                Module = OffboardingModuleName,
                SubModule = OffboardingSubModuleName,
                RoleCode = roleCode
            },
            cancellationToken: cancellationToken);

        var scopedRows = new List<ResourceOffboardingRequestRow>();

        foreach (var row in rows)
        {
            var resource = await LoadResourceSnapshotAsync(row.ResourceId, cancellationToken);

            if (resource is not null &&
                await CanAccessResourceScopeAsync(currentUser.UserId, resource, cancellationToken))
            {
                scopedRows.Add(row);
            }
        }

        return scopedRows;
    }

    public async Task<ResourceTransferRequestRow?> GetTransferReviewAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        NormalizeRequired(requestNo, nameof(requestNo));

        const string sql = """
            SELECT
                requestno AS RequestNo,
                resourceid AS ResourceId,
                COALESCE(resourcename, '') AS ResourceName,
                oldparentresourceid AS OldParentResourceId,
                COALESCE(oldparentname, '') AS OldParentName,
                newparentresourceid AS NewParentResourceId,
                COALESCE(newparentname, '') AS NewParentName,
                COALESCE(oldprojectcode, '') AS OldProjectCode,
                COALESCE(newprojectcode, '') AS NewProjectCode,
                COALESCE(requestedbyuserid, '') AS RequestedByUserId,
                requestedatutc AS RequestedAtUtc,
                COALESCE(workflowcode, '') AS WorkflowCode,
                '' AS CurrentRoleCode,
                COALESCE(status, '') AS Status,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks
            FROM resourcetransferrequests
            WHERE requestno = @RequestNo
              AND resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceTransferRequestRow?>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    public async Task<ResourceOffboardingRequestRow?> GetOffboardingReviewAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        NormalizeRequired(requestNo, nameof(requestNo));

        const string sql = """
            SELECT
                requestno AS RequestNo,
                resourceid AS ResourceId,
                COALESCE(userid, '') AS UserId,
                COALESCE(resourcename, '') AS ResourceName,
                COALESCE(oldresourcestatus, '') AS OldResourceStatus,
                COALESCE(oldprogressstatus, '') AS OldProgressStatus,
                COALESCE(oldresourceavailability, '') AS OldResourceAvailability,
                COALESCE(olduseractive, 0) AS OldUserActive,
                COALESCE(requestedbyuserid, '') AS RequestedByUserId,
                requestedatutc AS RequestedAtUtc,
                COALESCE(workflowcode, '') AS WorkflowCode,
                '' AS CurrentRoleCode,
                COALESCE(status, '') AS Status,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks,
                COALESCE(deactivatelogin, 1) AS DeactivateLogin
            FROM resourceoffboardingrequests
            WHERE requestno = @RequestNo
              AND resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceOffboardingRequestRow?>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    public async Task ApproveTransferAsync(
        ResourceLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        await ApproveLifecycleRequestAsync(
            decision,
            TransferModuleName,
            TransferSubModuleName,
            "resourcetransferrequests",
            FinalizeTransferAsync,
            cancellationToken);
    }

    public async Task RejectTransferAsync(
        ResourceLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        await RejectLifecycleRequestAsync(
            decision,
            TransferModuleName,
            TransferSubModuleName,
            "resourcetransferrequests",
            cancellationToken);
    }

    public async Task ApproveOffboardingAsync(
        ResourceLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        await ApproveLifecycleRequestAsync(
            decision,
            OffboardingModuleName,
            OffboardingSubModuleName,
            "resourceoffboardingrequests",
            FinalizeOffboardingAsync,
            cancellationToken);
    }

    public async Task RejectOffboardingAsync(
        ResourceLifecycleDecision decision,
        CancellationToken cancellationToken = default)
    {
        await RejectLifecycleRequestAsync(
            decision,
            OffboardingModuleName,
            OffboardingSubModuleName,
            "resourceoffboardingrequests",
            cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceLifecycleHistoryRow>> GetTransferHistoryAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        await EnsureViewRightAsync(TransferModuleName, cancellationToken);

        const string sql = """
            SELECT
                transferno AS ReferenceNo,
                requestno AS RequestNo,
                resourceid AS ResourceId,
                COALESCE(resourcename, '') AS ResourceName,
                COALESCE(transferredbyuserid, '') AS ActionByUserId,
                transferredatutc AS ActionAtUtc,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks
            FROM resourcetransferhistory
            WHERE resourceid = @ResourceId
            ORDER BY transferredatutc DESC, autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ResourceLifecycleHistoryRow>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ResourceLifecycleHistoryRow>> GetOffboardingHistoryAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        await EnsureViewRightAsync(OffboardingModuleName, cancellationToken);

        const string sql = """
            SELECT
                offboardingno AS ReferenceNo,
                requestno AS RequestNo,
                resourceid AS ResourceId,
                COALESCE(resourcename, '') AS ResourceName,
                COALESCE(offboardedbyuserid, '') AS ActionByUserId,
                offboardedatutc AS ActionAtUtc,
                COALESCE(reason, '') AS Reason,
                COALESCE(remarks, '') AS Remarks
            FROM resourceoffboardinghistory
            WHERE resourceid = @ResourceId
            ORDER BY offboardedatutc DESC, autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ResourceLifecycleHistoryRow>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task ApproveLifecycleRequestAsync(
        ResourceLifecycleDecision decision,
        string moduleName,
        string subModuleName,
        string requestTable,
        Func<string, int, string, CancellationToken, Task> finalizer,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.RequestNo))
            throw new ArgumentException("Request number is required.", nameof(decision.RequestNo));

        if (decision.ResourceId <= 0)
            throw new ArgumentException("Resource ID is required.", nameof(decision.ResourceId));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            moduleName,
            UserAccessRight.Approve,
            "You do not have rights to approve this request.",
            cancellationToken);

        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            moduleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var resource = await LoadResourceSnapshotAsync(decision.ResourceId, cancellationToken);

        if (resource is null)
            throw new InvalidOperationException("Resource could not be found.");

        await EnsureResourceWithinScopeAsync(currentUser.UserId, resource, cancellationToken);

        var workflow = await _workflowService.GetWorkflowByCodeAsync(pending.WorkflowCode);

        if (workflow is null)
            throw new InvalidOperationException("The workflow attached to this request was not found.");

        var level = await _workflowService.GetRoleLevelAsync(
            pending.WorkflowCode,
            currentRoleCode);

        var nextRoleCode = await _workflowService.GetNextRoleAsync(
            pending.WorkflowCode,
            currentRoleCode);

        await MarkApprovalLevelAsync(
            requestTable,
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
            moduleName,
            pending.WorkflowCode,
            currentRoleCode,
            nextRoleCode,
            pending.SenderCode ?? currentUser.UserId,
            decision.ResourceId,
            subModuleName);

        if (string.IsNullOrWhiteSpace(nextRoleCode))
        {
            await finalizer(
                decision.RequestNo,
                decision.ResourceId,
                currentUser.UserId,
                cancellationToken);

            if (string.Equals(moduleName, TransferModuleName, StringComparison.OrdinalIgnoreCase))
            {
                await _notificationService.NotifyTransferRequesterApprovedAsync(
                    decision.RequestNo,
                    decision.ResourceId,
                    cancellationToken);
            }
            else if (string.Equals(moduleName, OffboardingModuleName, StringComparison.OrdinalIgnoreCase))
            {
                await _notificationService.NotifyOffboardingRequesterApprovedAsync(
                    decision.RequestNo,
                    decision.ResourceId,
                    cancellationToken);
            }
        }
        else
        {
            await UpdateRequestStatusAsync(
                requestTable,
                decision.RequestNo,
                decision.ResourceId,
                "Pending",
                null,
                null,
                null,
                cancellationToken);

            if (string.Equals(moduleName, TransferModuleName, StringComparison.OrdinalIgnoreCase))
            {
                await _notificationService.NotifyTransferApproverAsync(
                    nextRoleCode,
                    decision.RequestNo,
                    decision.ResourceId,
                    pending.WorkflowCode,
                    cancellationToken);
            }
            else if (string.Equals(moduleName, OffboardingModuleName, StringComparison.OrdinalIgnoreCase))
            {
                await _notificationService.NotifyOffboardingApproverAsync(
                    nextRoleCode,
                    decision.RequestNo,
                    decision.ResourceId,
                    pending.WorkflowCode,
                    cancellationToken);
            }
        }

        _logger.LogInformation(
            "Lifecycle request approved. Module: {Module}, RequestNo: {RequestNo}, ResourceId: {ResourceId}, RoleCode: {RoleCode}, NextRole: {NextRole}",
            moduleName,
            decision.RequestNo,
            decision.ResourceId,
            currentRoleCode,
            nextRoleCode ?? "FINAL");
    }

    private async Task RejectLifecycleRequestAsync(
        ResourceLifecycleDecision decision,
        string moduleName,
        string subModuleName,
        string requestTable,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.Comment))
            throw new ArgumentException("A rejection comment is required.", nameof(decision.Comment));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            moduleName,
            UserAccessRight.Approve,
            "You do not have rights to reject this request.",
            cancellationToken);

        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            moduleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var level = await _workflowService.GetRoleLevelAsync(
            pending.WorkflowCode,
            currentRoleCode);

        await MarkApprovalLevelAsync(
            requestTable,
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
            moduleName,
            pending.WorkflowCode,
            currentRoleCode,
            nextRoleCode: null,
            pending.SenderCode ?? currentUser.UserId,
            decision.ResourceId,
            subModuleName);

        await UpdateRequestStatusAsync(
            requestTable,
            decision.RequestNo,
            decision.ResourceId,
            "Rejected",
            currentUser.UserId,
            "rejected",
            decision.Comment,
            cancellationToken);
        if (string.Equals(moduleName, TransferModuleName, StringComparison.OrdinalIgnoreCase))
        {
            await _notificationService.NotifyTransferRequesterRejectedAsync(
                decision.RequestNo,
                decision.ResourceId,
                decision.Comment,
                cancellationToken);
        }
        else if (string.Equals(moduleName, OffboardingModuleName, StringComparison.OrdinalIgnoreCase))
        {
            await _notificationService.NotifyOffboardingRequesterRejectedAsync(
                decision.RequestNo,
                decision.ResourceId,
                decision.Comment,
                cancellationToken);
        }
        _logger.LogInformation(
            "Lifecycle request rejected. Module: {Module}, RequestNo: {RequestNo}, ResourceId: {ResourceId}, RoleCode: {RoleCode}",
            moduleName,
            decision.RequestNo,
            decision.ResourceId,
            currentRoleCode);
    }

    private async Task FinalizeTransferAsync(
        string requestNo,
        int resourceId,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        var request = await GetTransferReviewAsync(requestNo, resourceId, cancellationToken);

        if (request is null)
            throw new InvalidOperationException("Transfer request could not be found.");

        var transferNo = await GenerateTransferHistoryNoAsync(cancellationToken);

        const string insertHistorySql = """
            INSERT INTO resourcetransferhistory
            (
                transferno,
                requestno,
                resourceid,
                resourcename,
                oldparentresourceid,
                oldparentname,
                newparentresourceid,
                newparentname,
                oldprojectcode,
                newprojectcode,
                transferredbyuserid,
                reason,
                remarks
            )
            VALUES
            (
                @TransferNo,
                @RequestNo,
                @ResourceId,
                @ResourceName,
                @OldParentResourceId,
                @OldParentName,
                @NewParentResourceId,
                @NewParentName,
                @OldProjectCode,
                @NewProjectCode,
                @TransferredByUserId,
                @Reason,
                @Remarks
            );
            """;

        await _db.ExecuteAsync(
            insertHistorySql,
            new
            {
                TransferNo = transferNo,
                request.RequestNo,
                request.ResourceId,
                request.ResourceName,
                request.OldParentResourceId,
                request.OldParentName,
                request.NewParentResourceId,
                request.NewParentName,
                request.OldProjectCode,
                request.NewProjectCode,
                TransferredByUserId = approvedByUserId,
                request.Reason,
                request.Remarks
            },
            cancellationToken: cancellationToken);

        const string updateResourceSql = """
            UPDATE resources
            SET
                parentresourceid = @NewParentResourceId,
                projectcode = @NewProjectCode
            WHERE resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            updateResourceSql,
            new
            {
                request.ResourceId,
                request.NewParentResourceId,
                request.NewProjectCode
            },
            cancellationToken: cancellationToken);

        const string updateUserSql = """
            UPDATE users
            SET parentresourceid = @NewParentResourceId
            WHERE userid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            updateUserSql,
            new
            {
                ResourceId = request.ResourceId.ToString(),
                request.NewParentResourceId
            },
            cancellationToken: cancellationToken);

        await UpdateRequestStatusAsync(
            "resourcetransferrequests",
            requestNo,
            resourceId,
            "Approved",
            approvedByUserId,
            "approved",
            null,
            cancellationToken);
    }

    private async Task FinalizeOffboardingAsync(
        string requestNo,
        int resourceId,
        string approvedByUserId,
        CancellationToken cancellationToken)
    {
        var request = await GetOffboardingReviewAsync(requestNo, resourceId, cancellationToken);

        if (request is null)
            throw new InvalidOperationException("Offboarding request could not be found.");

        var offboardingNo = await GenerateOffboardingHistoryNoAsync(cancellationToken);

        const string insertHistorySql = """
            INSERT INTO resourceoffboardinghistory
            (
                offboardingno,
                requestno,
                resourceid,
                userid,
                resourcename,
                oldresourcestatus,
                oldprogressstatus,
                oldresourceavailability,
                olduseractive,
                offboardedbyuserid,
                reason,
                remarks
            )
            VALUES
            (
                @OffboardingNo,
                @RequestNo,
                @ResourceId,
                @UserId,
                @ResourceName,
                @OldResourceStatus,
                @OldProgressStatus,
                @OldResourceAvailability,
                @OldUserActive,
                @OffboardedByUserId,
                @Reason,
                @Remarks
            );
            """;

        await _db.ExecuteAsync(
            insertHistorySql,
            new
            {
                OffboardingNo = offboardingNo,
                request.RequestNo,
                request.ResourceId,
                request.UserId,
                request.ResourceName,
                request.OldResourceStatus,
                request.OldProgressStatus,
                request.OldResourceAvailability,
                request.OldUserActive,
                OffboardedByUserId = approvedByUserId,
                request.Reason,
                request.Remarks
            },
            cancellationToken: cancellationToken);

        const string updateResourceSql = """
            UPDATE resources
            SET
                resourcestatus = 'Offboarded',
                progressstatus = 'Offboarded',
                resourceavailability = 'Unavailable',
                offboardedbyuserid = @OffboardedByUserId,
                offboardedatutc = UTC_TIMESTAMP(),
                offboardingreason = @Reason
            WHERE resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            updateResourceSql,
            new
            {
                ResourceId = request.ResourceId,
                OffboardedByUserId = approvedByUserId,
                request.Reason
            },
            cancellationToken: cancellationToken);

        if (request.DeactivateLogin)
        {
            const string deactivateUserSql = """
                UPDATE users
                SET isactive = 0
                WHERE userid = @UserId;
                """;

            await _db.ExecuteAsync(
                deactivateUserSql,
                new { UserId = request.ResourceId.ToString() },
                cancellationToken: cancellationToken);

            const string revokeRefreshTokensSql = """
                UPDATE apprefreshtokens
                SET revokedatutc = UTC_TIMESTAMP()
                WHERE userid = @UserId
                  AND revokedatutc IS NULL;
                """;

            await _db.ExecuteAsync(
                revokeRefreshTokensSql,
                new { UserId = request.ResourceId.ToString() },
                cancellationToken: cancellationToken);
        }

        await UpdateRequestStatusAsync(
            "resourceoffboardingrequests",
            requestNo,
            resourceId,
            "Approved",
            approvedByUserId,
            "approved",
            null,
            cancellationToken);
    }

    private async Task MarkApprovalLevelAsync(
        string tableName,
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
            UPDATE {tableName}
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
        string tableName,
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
            sql = $"""
                UPDATE {tableName}
                SET
                    status = @Status,
                    approvedbyuserid = @UserId,
                    approvedatutc = UTC_TIMESTAMP()
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }
        else if (string.Equals(action, "rejected", StringComparison.OrdinalIgnoreCase))
        {
            sql = $"""
                UPDATE {tableName}
                SET
                    status = @Status,
                    rejectedbyuserid = @UserId,
                    rejectedatutc = UTC_TIMESTAMP(),
                    rejectionreason = @Reason
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }
        else
        {
            sql = $"""
                UPDATE {tableName}
                SET status = @Status
                WHERE requestno = @RequestNo
                  AND resourceid = @ResourceId;
                """;
        }

        await _db.ExecuteAsync(
            sql,
            new
            {
                Status = status,
                UserId = userId,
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

    private async Task<ResourceSnapshot?> LoadResourceSnapshotAsync(
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                r.resourceid AS ResourceId,
                COALESCE(r.resourcename, '') AS ResourceName,
                r.parentresourceid AS ParentResourceId,
                COALESCE(parent.fullname, parent.username, '') AS ParentResourceName,
                COALESCE(r.projectcode, '') AS ProjectCode,
                COALESCE(r.resourcestatus, '') AS ResourceStatus,
                COALESCE(r.progressstatus, '') AS ProgressStatus,
                COALESCE(r.resourceavailability, '') AS ResourceAvailability,
                COALESCE(u.userid, '') AS UserId,
                COALESCE(u.isactive, 0) AS IsUserActive
            FROM resources r
            LEFT JOIN users parent
                ON parent.id = r.parentresourceid
            LEFT JOIN users u
                ON u.userid REGEXP '^[0-9]+$'
            AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
            WHERE r.resourceid = @ResourceId
            ORDER BY r.autonumber DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceSnapshot?>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }

    private async Task<ParentUserSnapshot?> LoadParentUserAsync(
        int userPrimaryKey,
        CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            u.id AS UserPrimaryKey,
            COALESCE(u.userid, '') AS UserId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, CONCAT('User ', u.userid)) AS DisplayName,
            COALESCE(r.projectcode, '') AS ProjectCode,
            COALESCE(r.resourcestatus, '') AS ResourceStatus
        FROM users u
        LEFT JOIN resources r
            ON u.userid REGEXP '^[0-9]+$'
        AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
        WHERE u.id = @UserPrimaryKey
          AND u.isactive = 1
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<ParentUserSnapshot?>(
            sql,
            new { UserPrimaryKey = userPrimaryKey },
            cancellationToken: cancellationToken);
    }
    private async Task<bool> HasPendingTransferAsync(
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM resourcetransferrequests
            WHERE resourceid = @ResourceId
              AND status = 'Pending';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    private async Task<bool> HasPendingOffboardingAsync(
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM resourceoffboardingrequests
            WHERE resourceid = @ResourceId
              AND status = 'Pending';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    private async Task EnsureViewRightAsync(
        string rightCode,
        CancellationToken cancellationToken)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            rightCode,
            UserAccessRight.View,
            "You do not have rights to view this history.",
            cancellationToken);
    }

    private async Task EnsureRightAsync(
        string userId,
        string rightCode,
        UserAccessRight right,
        string message,
        CancellationToken cancellationToken)
    {
        var allowed = await _rightsService.HasPermissionAsync(
            userId,
            rightCode,
            right,
            cancellationToken);

        if (!allowed)
            throw new UnauthorizedAccessException(message);
    }

    private async Task<CurrentUserContext> GetRequiredCurrentUserAsync(
        CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
            throw new UnauthorizedAccessException("You must be logged in to perform this action.");

        return currentUser;
    }

    private async Task EnsureResourceWithinScopeAsync(
        string currentUserId,
        ResourceSnapshot resource,
        CancellationToken cancellationToken)
    {
        if (!await CanAccessResourceScopeAsync(currentUserId, resource, cancellationToken))
            throw new UnauthorizedAccessException("This resource is outside your allowed resource scope.");
    }
    public async Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetTransferResourceOptionsAsync(
    CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.Create,
            "You do not have rights to submit resource transfer requests.",
            cancellationToken);

        var hasAccessAll = await _securityScopeService
            .CurrentUserHasAccessAllAsync(cancellationToken);

        var conditions = new List<string>
    {
        "COALESCE(r.resourcestatus, '') <> 'Offboarded'"
    };

        var parameters = new Dictionary<string, object?>();

        if (!hasAccessAll)
        {
            var canUseProjectContext = await _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ProjectSwitchingRightCode,
                UserAccessRight.View,
                cancellationToken);

            var projectContext = await _projectContextService
                .GetCurrentProjectAsync(cancellationToken);

            if (canUseProjectContext &&
                projectContext.HasProject &&
                !projectContext.IsAllProjects)
            {
                conditions.Add("r.projectcode = @ProjectCode");
                parameters["ProjectCode"] = projectContext.ProjectId;
            }
            else
            {
                var currentUserPrimaryKey = await GetCurrentUserPrimaryKeyAsync(
                    currentUser.UserId,
                    cancellationToken);

                if (!currentUserPrimaryKey.HasValue || currentUserPrimaryKey.Value <= 0)
                    return Array.Empty<ResourceLifecycleResourceOption>();

                conditions.Add("r.parentresourceid = @ParentResourceId");
                parameters["ParentResourceId"] = currentUserPrimaryKey.Value;
            }
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var sql = $"""
        SELECT
            CAST(r.resourceid AS UNSIGNED) AS ResourceId,
            COALESCE(u.id, 0) AS UserPrimaryKey,
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            COALESCE(r.projectcode, '') AS ProjectCode,
            COALESCE(r.resourcestatus, '') AS ResourceStatus
        FROM resources r
        LEFT JOIN users u
            ON u.userid REGEXP '^[0-9]+$'
           AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
        {whereClause}
        ORDER BY r.projectcode, r.resourcename, r.resourceid;
        """;

        var rows = await _db.QueryAsync<ResourceLifecycleResourceOption>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    private async Task<bool> CanAccessResourceScopeAsync(
        string currentUserId,
        ResourceSnapshot resource,
        CancellationToken cancellationToken)
    {
        var hasAccessAll = await _securityScopeService.CurrentUserHasAccessAllAsync(cancellationToken);

        if (hasAccessAll)
            return true;

        var canUseProjectContext = await _rightsService.HasPermissionAsync(
            currentUserId,
            ProjectSwitchingRightCode,
            UserAccessRight.View,
            cancellationToken);

        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (canUseProjectContext &&
            projectContext.HasProject &&
            !projectContext.IsAllProjects &&
            string.Equals(projectContext.ProjectId, resource.ProjectCode, StringComparison.OrdinalIgnoreCase))
        {
            return true;
        }

        var currentUserPrimaryKey = await GetCurrentUserPrimaryKeyAsync(
            currentUserId,
            cancellationToken);

        return currentUserPrimaryKey.HasValue &&
               resource.ParentResourceId == currentUserPrimaryKey.Value;
    }

    private async Task<int?> GetCurrentUserPrimaryKeyAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT id
            FROM users
            WHERE userid = @UserId
            ORDER BY id DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<int?>(
            sql,
            new { UserId = userId.Trim() },
            cancellationToken: cancellationToken);
    }

    private async Task<string> GenerateTransferRequestNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(autonumber), 0) + 1
            FROM resourcetransferrequests;
            """;

        var next = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return $"RTR{next:D5}";
    }

    private async Task<string> GenerateTransferHistoryNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(autonumber), 0) + 1
            FROM resourcetransferhistory;
            """;

        var next = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return $"RTH{next:D5}";
    }

    private async Task<string> GenerateOffboardingRequestNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(autonumber), 0) + 1
            FROM resourceoffboardingrequests;
            """;

        var next = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return $"ROB{next:D5}";
    }

    private async Task<string> GenerateOffboardingHistoryNoAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COALESCE(MAX(autonumber), 0) + 1
            FROM resourceoffboardinghistory;
            """;

        var next = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return $"ROH{next:D5}";
    }
    public async Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetTransferParentOptionsAsync(
    int resourceId,
    CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            return Array.Empty<ResourceLifecycleResourceOption>();

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.Create,
            "You do not have rights to transfer resources.",
            cancellationToken);

        var resource = await LoadResourceSnapshotAsync(resourceId, cancellationToken);

        if (resource is null)
            return Array.Empty<ResourceLifecycleResourceOption>();

        await EnsureResourceWithinScopeAsync(
            currentUser.UserId,
            resource,
            cancellationToken);

        var hasAccessAll = await _securityScopeService
            .CurrentUserHasAccessAllAsync(cancellationToken);

        var conditions = new List<string>
        {
            "u.isactive = 1",
            "u.userid REGEXP '^[0-9]+$'",
            "r.resourceid IS NOT NULL",
            "CAST(r.resourceid AS UNSIGNED) <> @ResourceId",
            "COALESCE(r.resourcestatus, '') <> 'Offboarded'"
        };

        var parameters = new Dictionary<string, object?>
        {
            ["ResourceId"] = resourceId
        };

        if (!hasAccessAll)
        {
            conditions.Add("r.projectcode = @ProjectCode");
            parameters["ProjectCode"] = resource.ProjectCode;
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var sql = $"""
        SELECT
            CAST(r.resourceid AS UNSIGNED) AS ResourceId,
            u.id AS UserPrimaryKey,
            COALESCE(NULLIF(TRIM(r.resourcename), ''), NULLIF(TRIM(u.fullname), ''), CONCAT('User ', u.userid)) AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            COALESCE(r.projectcode, '') AS ProjectCode,
            COALESCE(r.resourcestatus, '') AS ResourceStatus
        FROM users u
        INNER JOIN resources r
            ON u.userid REGEXP '^[0-9]+$'
        AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
        {whereClause}
        ORDER BY r.projectcode, r.resourcename, r.resourceid;
        """;

        var rows = await _db.QueryAsync<ResourceLifecycleResourceOption>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ResourceLifecycleProjectOption>> GetTransferProjectOptionsAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            return Array.Empty<ResourceLifecycleProjectOption>();

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.Create,
            "You do not have rights to transfer resources.",
            cancellationToken);

        var resource = await LoadResourceSnapshotAsync(resourceId, cancellationToken);

        if (resource is null)
            return Array.Empty<ResourceLifecycleProjectOption>();

        await EnsureResourceWithinScopeAsync(
            currentUser.UserId,
            resource,
            cancellationToken);

        var hasAccessAll = await _securityScopeService
            .CurrentUserHasAccessAllAsync(cancellationToken);

        if (!hasAccessAll)
        {
            return new List<ResourceLifecycleProjectOption>
        {
            new()
            {
                ProjectCode = resource.ProjectCode
            }
        };
        }

        const string sql = """
        SELECT DISTINCT
            COALESCE(projectcode, '') AS ProjectCode
        FROM resources
        WHERE projectcode IS NOT NULL
          AND TRIM(projectcode) <> ''
        ORDER BY projectcode;
        """;

        var rows = await _db.QueryAsync<ResourceLifecycleProjectOption>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ResourceLifecycleResourceOption>> GetOffboardingResourceOptionsAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            OffboardingModuleName,
            UserAccessRight.Create,
            "You do not have rights to submit resource offboarding requests.",
            cancellationToken);

        var hasAccessAll = await _securityScopeService
            .CurrentUserHasAccessAllAsync(cancellationToken);

        var conditions = new List<string>
    {
        "COALESCE(r.resourcestatus, '') <> 'Offboarded'"
    };

        var parameters = new Dictionary<string, object?>();

        if (!hasAccessAll)
        {
            var canUseProjectContext = await _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ProjectSwitchingRightCode,
                UserAccessRight.View,
                cancellationToken);

            var projectContext = await _projectContextService
                .GetCurrentProjectAsync(cancellationToken);

            if (canUseProjectContext &&
                projectContext.HasProject &&
                !projectContext.IsAllProjects)
            {
                conditions.Add("r.projectcode = @ProjectCode");
                parameters["ProjectCode"] = projectContext.ProjectId;
            }
            else
            {
                var currentUserPrimaryKey = await GetCurrentUserPrimaryKeyAsync(
                    currentUser.UserId,
                    cancellationToken);

                if (!currentUserPrimaryKey.HasValue || currentUserPrimaryKey.Value <= 0)
                    return Array.Empty<ResourceLifecycleResourceOption>();

                conditions.Add("r.parentresourceid = @ParentResourceId");
                parameters["ParentResourceId"] = currentUserPrimaryKey.Value;
            }
        }

        var whereClause = "WHERE " + string.Join(" AND ", conditions);

        var sql = $"""
        SELECT
            CAST(r.resourceid AS UNSIGNED) AS ResourceId,
            COALESCE(u.id, 0) AS UserPrimaryKey,
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
            COALESCE(r.resourcetype, '') AS ResourceType,
            COALESCE(r.projectcode, '') AS ProjectCode,
            COALESCE(r.resourcestatus, '') AS ResourceStatus
        FROM resources r
        LEFT JOIN users u
            ON u.userid REGEXP '^[0-9]+$'
        AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
        {whereClause}
        ORDER BY r.projectcode, r.resourcename, r.resourceid;
        """;

        var rows = await _db.QueryAsync<ResourceLifecycleResourceOption>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<IReadOnlyList<ResourceLifecycleRequestListItem>> GetTransferRequestsAsync(
    CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canView = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.View,
            cancellationToken);

        if (!canView)
            return Array.Empty<ResourceLifecycleRequestListItem>();

        var currentRoleCode = await GetCurrentRoleCodeSafeAsync();

        const string sql = """
        SELECT
            1 AS RequestType,
            tr.requestno AS RequestNo,
            tr.resourceid AS ResourceId,
            COALESCE(tr.resourcename, r.resourcename, CONCAT('Resource ', tr.resourceid)) AS ResourceName,
            COALESCE(tr.oldparentname, '') AS OldParentName,
            COALESCE(tr.newparentname, '') AS NewParentName,
            COALESCE(tr.oldprojectcode, '') AS OldProjectCode,
            COALESCE(tr.newprojectcode, '') AS NewProjectCode,
            COALESCE(tr.requestedbyuserid, '') AS RequestedByUserId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, tr.requestedbyuserid) AS RequestedByName,
            tr.requestedatutc AS RequestedAtUtc,
            COALESCE(tr.workflowcode, '') AS WorkflowCode,
            COALESCE(tr.status, '') AS Status,
            COALESCE(pa.rolecode, '') AS CurrentRoleCode,
            COALESCE(tr.reason, '') AS Reason,
            COALESCE(tr.remarks, '') AS Remarks,
            0 AS DeactivateLogin,
            CASE WHEN pa.refno IS NOT NULL THEN 1 ELSE 0 END AS CanApproveCurrentUser,
            CASE WHEN pa.refno IS NOT NULL THEN 1 ELSE 0 END AS CanRejectCurrentUser
        FROM resourcetransferrequests tr
        LEFT JOIN resources r
            ON r.resourceid = tr.resourceid
        LEFT JOIN users u
            ON u.userid = tr.requestedbyuserid
        LEFT JOIN pendingapproval pa
            ON pa.refno = tr.requestno
           AND pa.resourceid = tr.resourceid
           AND pa.module = @Module
           AND pa.submodule = @SubModule
           AND pa.rolecode = @CurrentRoleCode
        ORDER BY tr.requestedatutc DESC, tr.autonumber DESC;
        """;

        var rows = (await _db.QueryAsync<ResourceLifecycleRequestListItem>(
            sql,
            new
            {
                Module = TransferModuleName,
                SubModule = TransferSubModuleName,
                CurrentRoleCode = currentRoleCode
            },
            cancellationToken: cancellationToken)).ToList();

        return await FilterLifecycleRequestRowsByScopeAsync(
            currentUser.UserId,
            rows,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceLifecycleRequestListItem>> GetOffboardingRequestsAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canView = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            OffboardingModuleName,
            UserAccessRight.View,
            cancellationToken);

        if (!canView)
            return Array.Empty<ResourceLifecycleRequestListItem>();

        var currentRoleCode = await GetCurrentRoleCodeSafeAsync();

        const string sql = """
        SELECT
            2 AS RequestType,
            ob.requestno AS RequestNo,
            ob.resourceid AS ResourceId,
            COALESCE(ob.resourcename, r.resourcename, CONCAT('Resource ', ob.resourceid)) AS ResourceName,
            '' AS OldParentName,
            '' AS NewParentName,
            COALESCE(r.projectcode, '') AS OldProjectCode,
            COALESCE(r.projectcode, '') AS NewProjectCode,
            COALESCE(ob.requestedbyuserid, '') AS RequestedByUserId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, ob.requestedbyuserid) AS RequestedByName,
            ob.requestedatutc AS RequestedAtUtc,
            COALESCE(ob.workflowcode, '') AS WorkflowCode,
            COALESCE(ob.status, '') AS Status,
            COALESCE(pa.rolecode, '') AS CurrentRoleCode,
            COALESCE(ob.reason, '') AS Reason,
            COALESCE(ob.remarks, '') AS Remarks,
            COALESCE(ob.deactivatelogin, 1) AS DeactivateLogin,
            CASE WHEN pa.refno IS NOT NULL THEN 1 ELSE 0 END AS CanApproveCurrentUser,
            CASE WHEN pa.refno IS NOT NULL THEN 1 ELSE 0 END AS CanRejectCurrentUser
        FROM resourceoffboardingrequests ob
        LEFT JOIN resources r
            ON r.resourceid = ob.resourceid
        LEFT JOIN users u
            ON u.userid = ob.requestedbyuserid
        LEFT JOIN pendingapproval pa
            ON pa.refno = ob.requestno
           AND pa.resourceid = ob.resourceid
           AND pa.module = @Module
           AND pa.submodule = @SubModule
           AND pa.rolecode = @CurrentRoleCode
        ORDER BY ob.requestedatutc DESC, ob.autonumber DESC;
        """;

        var rows = (await _db.QueryAsync<ResourceLifecycleRequestListItem>(
            sql,
            new
            {
                Module = OffboardingModuleName,
                SubModule = OffboardingSubModuleName,
                CurrentRoleCode = currentRoleCode
            },
            cancellationToken: cancellationToken)).ToList();

        return await FilterLifecycleRequestRowsByScopeAsync(
            currentUser.UserId,
            rows,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceLifecycleHistoryListItem>> GetAllTransferHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            TransferModuleName,
            UserAccessRight.View,
            "You do not have rights to view transfer history.",
            cancellationToken);

        const string sql = """
        SELECT
            1 AS RequestType,
            th.transferno AS ReferenceNo,
            th.requestno AS RequestNo,
            th.resourceid AS ResourceId,
            COALESCE(th.resourcename, r.resourcename, CONCAT('Resource ', th.resourceid)) AS ResourceName,
            COALESCE(th.oldparentname, '') AS OldParentName,
            COALESCE(th.newparentname, '') AS NewParentName,
            COALESCE(th.oldprojectcode, '') AS OldProjectCode,
            COALESCE(th.newprojectcode, '') AS NewProjectCode,
            COALESCE(th.transferredbyuserid, '') AS ActionByUserId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, th.transferredbyuserid) AS ActionByName,
            th.transferredatutc AS ActionAtUtc,
            COALESCE(th.reason, '') AS Reason,
            COALESCE(th.remarks, '') AS Remarks
        FROM resourcetransferhistory th
        LEFT JOIN resources r
            ON r.resourceid = th.resourceid
        LEFT JOIN users u
            ON u.userid = th.transferredbyuserid
        ORDER BY th.transferredatutc DESC, th.autonumber DESC;
        """;

        var rows = (await _db.QueryAsync<ResourceLifecycleHistoryListItem>(
            sql,
            new { },
            cancellationToken: cancellationToken)).ToList();

        return await FilterLifecycleHistoryRowsByScopeAsync(
            currentUser.UserId,
            rows,
            cancellationToken);
    }

    public async Task<IReadOnlyList<ResourceLifecycleHistoryListItem>> GetAllOffboardingHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        await EnsureRightAsync(
            currentUser.UserId,
            OffboardingModuleName,
            UserAccessRight.View,
            "You do not have rights to view offboarding history.",
            cancellationToken);

        const string sql = """
        SELECT
            2 AS RequestType,
            oh.offboardingno AS ReferenceNo,
            oh.requestno AS RequestNo,
            oh.resourceid AS ResourceId,
            COALESCE(oh.resourcename, r.resourcename, CONCAT('Resource ', oh.resourceid)) AS ResourceName,
            '' AS OldParentName,
            '' AS NewParentName,
            COALESCE(r.projectcode, '') AS OldProjectCode,
            COALESCE(r.projectcode, '') AS NewProjectCode,
            COALESCE(oh.offboardedbyuserid, '') AS ActionByUserId,
            COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, oh.offboardedbyuserid) AS ActionByName,
            oh.offboardedatutc AS ActionAtUtc,
            COALESCE(oh.reason, '') AS Reason,
            COALESCE(oh.remarks, '') AS Remarks
        FROM resourceoffboardinghistory oh
        LEFT JOIN resources r
            ON r.resourceid = oh.resourceid
        LEFT JOIN users u
            ON u.userid = oh.offboardedbyuserid
        ORDER BY oh.offboardedatutc DESC, oh.autonumber DESC;
        """;

        var rows = (await _db.QueryAsync<ResourceLifecycleHistoryListItem>(
            sql,
            new { },
            cancellationToken: cancellationToken)).ToList();

        return await FilterLifecycleHistoryRowsByScopeAsync(
            currentUser.UserId,
            rows,
            cancellationToken);
    }

    public async Task<ResourceLifecycleCounts> GetLifecycleCountsAsync(
        CancellationToken cancellationToken = default)
    {
        var transferRequests = await GetTransferRequestsAsync(cancellationToken);
        var offboardingRequests = await GetOffboardingRequestsAsync(cancellationToken);

        var pendingTransfer = await GetPendingTransferRequestsForCurrentApproverAsync(cancellationToken);
        var pendingOffboarding = await GetPendingOffboardingRequestsForCurrentApproverAsync(cancellationToken);

        var transferHistory = await GetAllTransferHistoryAsync(cancellationToken);
        var offboardingHistory = await GetAllOffboardingHistoryAsync(cancellationToken);

        return new ResourceLifecycleCounts
        {
            TransferRequests = transferRequests.Count,
            OffboardingRequests = offboardingRequests.Count,
            PendingTransferApprovals = pendingTransfer.Count,
            PendingOffboardingApprovals = pendingOffboarding.Count,
            TransferHistory = transferHistory.Count,
            OffboardingHistory = offboardingHistory.Count
        };
    }
    private async Task<string> GetCurrentRoleCodeSafeAsync()
    {
        try
        {
            return await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();
        }
        catch
        {
            return string.Empty;
        }
    }

    private async Task<IReadOnlyList<ResourceLifecycleRequestListItem>> FilterLifecycleRequestRowsByScopeAsync(
        string currentUserId,
        IReadOnlyList<ResourceLifecycleRequestListItem> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
            return rows;

        var filtered = new List<ResourceLifecycleRequestListItem>();

        foreach (var row in rows)
        {
            var resource = await LoadResourceSnapshotAsync(row.ResourceId, cancellationToken);

            if (resource is not null &&
                await CanAccessResourceScopeAsync(currentUserId, resource, cancellationToken))
            {
                filtered.Add(row);
            }
        }

        return filtered;
    }

    private async Task<IReadOnlyList<ResourceLifecycleHistoryListItem>> FilterLifecycleHistoryRowsByScopeAsync(
        string currentUserId,
        IReadOnlyList<ResourceLifecycleHistoryListItem> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
            return rows;

        var filtered = new List<ResourceLifecycleHistoryListItem>();

        foreach (var row in rows)
        {
            var resource = await LoadResourceSnapshotAsync(row.ResourceId, cancellationToken);

            if (resource is not null &&
                await CanAccessResourceScopeAsync(currentUserId, resource, cancellationToken))
            {
                filtered.Add(row);
            }
        }

        return filtered;
    }
    private static bool IsOffboarded(string? status)
    {
        return string.Equals(status?.Trim(), "Offboarded", StringComparison.OrdinalIgnoreCase);
    }

    private static string NormalizeRequired(string value, string name)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{name} is required.", name);

        return value.Trim();
    }

    private sealed class ResourceSnapshot
    {
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public int? ParentResourceId { get; set; }
        public string ParentResourceName { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string ResourceStatus { get; set; } = string.Empty;
        public string ProgressStatus { get; set; } = string.Empty;
        public string ResourceAvailability { get; set; } = string.Empty;
        public string UserId { get; set; } = string.Empty;
        public bool IsUserActive { get; set; }
    }

    private sealed class ParentUserSnapshot
    {
        public int UserPrimaryKey { get; set; }
        public string UserId { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string ResourceStatus { get; set; } = string.Empty;
    }
}