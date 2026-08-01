using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Interfaces;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;


namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public sealed class ChildResourceCreationApprovalService : IChildResourceCreationApprovalService
{
    private const string ModuleName = "childresourcecreation";
    private const string SubModuleName = "HumanChildResource";
    private const string ResourceCreationRightCode = "resourcecreation";

    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly IAuthenticationService _authenticationService;
    private readonly Addnewresourcerepository _resourceRepository;
    private readonly ILogger<ChildResourceCreationApprovalService> _logger;

    public ChildResourceCreationApprovalService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService,
        IOnlineUserActionRightsService rightsService,
        IAuthenticationService authenticationService,
        Addnewresourcerepository resourceRepository,
        ILogger<ChildResourceCreationApprovalService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _pendingApprovalService = pendingApprovalService ?? throw new ArgumentNullException(nameof(pendingApprovalService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _authenticationService = authenticationService ?? throw new ArgumentNullException(nameof(authenticationService));
        _resourceRepository = resourceRepository ?? throw new ArgumentNullException(nameof(resourceRepository));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<ChildResourceCreationListItem>> GetPendingForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canApprove = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            ResourceCreationRightCode,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canApprove)
            return Array.Empty<ChildResourceCreationListItem>();

        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        const string sql = """
            SELECT
                pa.refno AS RequestNo,
                pa.resourceid AS ResourceId,
                cr.requestedresourcename AS ResourceName,
                cr.requestedresourcetype AS ResourceType,
                cr.projectcode AS ProjectCode,
                cr.requestedbyuserid AS RequestedByUserId,
                COALESCE(u.fullname, u.username, cr.requestedbyuserid) AS RequestedByName,
                cr.status AS Status,
                cr.createdatutc AS RequestDate,
                pa.workflowcode AS WorkflowCode,
                pa.rolecode AS CurrentRoleCode
            FROM pendingapproval pa
            INNER JOIN childresourcecreationrequests cr
                ON cr.requestno = pa.refno
               AND cr.requestedresourceid = pa.resourceid
            LEFT JOIN users u
                ON u.userid = cr.requestedbyuserid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND cr.status = 'Pending'
            ORDER BY cr.createdatutc DESC, cr.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ChildResourceCreationListItem>(
            sql,
            new
            {
                Module = ModuleName,
                SubModule = SubModuleName,
                RoleCode = currentRoleCode
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ChildResourceCreationListItem>> GetRequestsForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);

        var canView = await _rightsService.HasPermissionAsync(
            currentUser.UserId,
            ResourceCreationRightCode,
            UserAccessRight.Approve,
            cancellationToken);

        if (!canView)
            return Array.Empty<ChildResourceCreationListItem>();

        const string sql = """
            SELECT
                cr.requestno AS RequestNo,
                cr.requestedresourceid AS ResourceId,
                cr.requestedresourcename AS ResourceName,
                cr.requestedresourcetype AS ResourceType,
                cr.projectcode AS ProjectCode,
                cr.requestedbyuserid AS RequestedByUserId,
                COALESCE(u.fullname, u.username, cr.requestedbyuserid) AS RequestedByName,
                cr.status AS Status,
                cr.createdatutc AS RequestDate,
                cr.workflowcode AS WorkflowCode,
                '' AS CurrentRoleCode
            FROM childresourcecreationrequests cr
            LEFT JOIN users u
                ON u.userid = cr.requestedbyuserid
            ORDER BY cr.createdatutc DESC, cr.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ChildResourceCreationListItem>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<ChildResourceCreationRequestRow> GetReviewAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(requestNo))
            throw new ArgumentException("Request number is required.", nameof(requestNo));

        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        const string sql = """
            SELECT
                requestno AS RequestNo,
                requestedresourceid AS RequestedResourceId,
                requestedresourcename AS RequestedResourceName,
                requestedresourcedescription AS RequestedResourceDescription,
                requestedresourcetype AS RequestedResourceType,
                requestedresourcecost AS RequestedResourceCost,
                requestedresourcelocation AS RequestedResourceLocation,
                requestedresourceavailability AS RequestedResourceAvailability,
                requestedresourcestatus AS RequestedResourceStatus,
                contactname AS ContactName,
                contactemail AS ContactEmail,
                phoneno AS PhoneNo,
                contactid AS ContactId,
                role AS Role,
                company AS Company,
                notes AS Notes,
                maxunits AS MaxUnits,
                projectcode AS ProjectCode,
                requestedbyuserid AS RequestedByUserId,
                requestedbyuserpk AS RequestedByUserPk,
                parentresourceid AS ParentResourceId,
                workflowcode AS WorkflowCode,
                status AS Status,
                requestremarks AS RequestRemarks,
                approvalremarks AS ApprovalRemarks,
                createdatutc AS CreatedAtUtc,
                approvedbyuserid AS ApprovedByUserId,
                approvedatutc AS ApprovedAtUtc,
                rejectedbyuserid AS RejectedByUserId,
                rejectedatutc AS RejectedAtUtc
            FROM childresourcecreationrequests
            WHERE requestno = @RequestNo
              AND requestedresourceid = @ResourceId
            LIMIT 1;
            """;

        var row = await _db.QueryFirstOrDefaultAsync<ChildResourceCreationRequestRow>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return row ?? throw new InvalidOperationException("Child resource creation request was not found.");
    }

    public async Task ApproveAsync(
        ChildResourceCreationDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This child resource request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var request = await GetReviewAsync(
            decision.RequestNo,
            decision.ResourceId,
            cancellationToken);

        if (!string.Equals(request.Status, "Pending", StringComparison.OrdinalIgnoreCase))
            throw new InvalidOperationException("Only pending child resource requests can be approved.");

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
            approved: true,
            status: string.IsNullOrWhiteSpace(nextRoleCode) ? "Approved" : "Pending",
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
                decision.Comment,
                cancellationToken);
        }

        _logger.LogInformation(
            "Child resource creation request approved. RequestNo: {RequestNo}, ResourceId: {ResourceId}, Approver: {Approver}, NextRole: {NextRole}",
            decision.RequestNo,
            decision.ResourceId,
            currentUser.UserId,
            nextRoleCode ?? "FINAL");
    }

    public async Task RejectAsync(
        ChildResourceCreationDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.Comment))
            throw new ArgumentException("A rejection comment is required.", nameof(decision.Comment));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            decision.RequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This child resource request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var level = await _workflowService.GetRoleLevelAsync(
            pending.WorkflowCode,
            currentRoleCode);

        await MarkApprovalLevelAsync(
            decision.RequestNo,
            decision.ResourceId,
            level,
            approved: false,
            status: "Rejected",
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

        const string rejectSql = """
            UPDATE childresourcecreationrequests
            SET
                status = 'Rejected',
                rejectedbyuserid = @RejectedByUserId,
                rejectedatutc = UTC_TIMESTAMP(),
                approvalremarks = @Comment
            WHERE requestno = @RequestNo
              AND requestedresourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(rejectSql, new
        {
            RejectedByUserId = currentUser.UserId,
            Comment = decision.Comment.Trim(),
            RequestNo = decision.RequestNo.Trim(),
            ResourceId = decision.ResourceId
        }, cancellationToken: cancellationToken);
    }

    private async Task FinalizeApprovedRequestAsync(
        ChildResourceCreationRequestRow request,
        string approvedByUserId,
        string comment,
        CancellationToken cancellationToken)
    {
        await EnsureResourceStillAvailableAsync(
            request.RequestedResourceId,
            request.ContactEmail,
            cancellationToken);

        await _authenticationService.CreateUserAsync(
            new AdminCreateUserRequest
            {
                UserId = request.RequestedResourceId.ToString(),
                FullName = request.RequestedResourceName,
                Email = request.ContactEmail,
                tel = request.PhoneNo,
                UserType = string.IsNullOrWhiteSpace(request.Role)
                    ? "Resource"
                    : request.Role,
                IsActive = true,
                RequirePasswordSetup = true,
                ParentResourceId = request.ParentResourceId
            },
            cancellationToken);

        await _resourceRepository.UpdateProvisionedResourceScopeAsync(
            new ResourceDetails
            {
                ResourceID = request.RequestedResourceId.ToString(),
                ResourceName = request.RequestedResourceName,
                ResourceDescription = request.RequestedResourceDescription,
                ResourceCost = Convert.ToDouble(request.RequestedResourceCost),
                ResourceLocation = request.RequestedResourceLocation,
                ResourceType = request.RequestedResourceType,
                ResourceAvailability = request.RequestedResourceAvailability,
                ResourceStatus = request.RequestedResourceStatus,
                ContactName = request.ContactName,
                EmailID = request.ContactEmail,
                PhoneNumber = request.PhoneNo,
                ContactId = request.ContactId,
                Role = request.Role,
                Company = request.Company,
                Notes = request.Notes,
                MaxUnits = Convert.ToDouble(request.MaxUnits),
                ParentResourceId = request.ParentResourceId
            },
            request.ProjectCode,
            request.ParentResourceId,
            cancellationToken);

        const string sql = """
            UPDATE childresourcecreationrequests
            SET
                status = 'Approved',
                approvedbyuserid = @ApprovedByUserId,
                approvedatutc = UTC_TIMESTAMP(),
                approvalremarks = @Comment
            WHERE requestno = @RequestNo
              AND requestedresourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(sql, new
        {
            ApprovedByUserId = approvedByUserId,
            Comment = comment?.Trim() ?? string.Empty,
            RequestNo = request.RequestNo,
            ResourceId = request.RequestedResourceId
        }, cancellationToken: cancellationToken);
    }

    private async Task EnsureResourceStillAvailableAsync(
        int resourceId,
        string email,
        CancellationToken cancellationToken)
    {
        var resourceExists = await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM resources WHERE resourceid = @ResourceId;",
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        if (resourceExists > 0)
            throw new InvalidOperationException("A resource with this ID already exists.");

        var userExists = await _db.ExecuteScalarAsync<int>(
            "SELECT COUNT(1) FROM users WHERE userid = @UserId OR email = @Email;",
            new
            {
                UserId = resourceId.ToString(),
                Email = email.Trim()
            },
            cancellationToken: cancellationToken);

        if (userExists > 0)
            throw new InvalidOperationException("A user with this ID or email already exists.");
    }

    private async Task MarkApprovalLevelAsync(
        string requestNo,
        int resourceId,
        int level,
        bool approved,
        string status,
        CancellationToken cancellationToken)
    {
        if (level is < 1 or > 5)
            throw new InvalidOperationException("Invalid approval level.");

        var column = $"level{level}role";
        var value = approved ? "1" : "2";

        var sql = $"""
            UPDATE childresourcecreationrequests
            SET
                {column} = @Value,
                status = @Status
            WHERE requestno = @RequestNo
              AND requestedresourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(sql, new
        {
            Value = value,
            Status = status,
            RequestNo = requestNo,
            ResourceId = resourceId
        }, cancellationToken: cancellationToken);
    }

    private async Task InsertWorkflowTrailAsync(
        string requestNo,
        int resourceId,
        string workflowCode,
        string appCode,
        string action,
        int level,
        string roleCode,
        string comment,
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

        await _db.ExecuteAsync(sql, new
        {
            RequestNo = requestNo,
            ResourceId = resourceId,
            WorkflowCode = workflowCode,
            AppCode = appCode,
            Action = action,
            Comment = string.IsNullOrWhiteSpace(comment) ? string.Empty : comment.Trim(),
            Level = level.ToString(),
            RoleName = roleCode,
            RoleCode = roleCode
        }, cancellationToken: cancellationToken);
    }

    private async Task<CurrentUserContext> GetRequiredCurrentUserAsync(
        CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
            throw new UnauthorizedAccessException("You must be logged in.");

        return currentUser;
    }
}