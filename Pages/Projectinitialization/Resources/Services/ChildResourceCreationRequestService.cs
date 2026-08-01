using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Model;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public sealed class ChildResourceCreationRequestService : IChildResourceCreationRequestService
{
    private const string FlowTypeCode = "childresourcecreation";
    private const string ModuleName = "childresourcecreation";
    private const string SubModuleName = "HumanChildResource";

    private readonly IDapperExecutor _db;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    private readonly ILogger<ChildResourceCreationRequestService> _logger;

    public ChildResourceCreationRequestService(
        IDapperExecutor db,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService,
        ILogger<ChildResourceCreationRequestService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _pendingApprovalService = pendingApprovalService ?? throw new ArgumentNullException(nameof(pendingApprovalService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ResourceProvisioningResult> SubmitHumanChildResourceRequestAsync(
        ResourceDetails resource,
        string projectCode,
        int parentUserPk,
        string requestedByUserId,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(resource);

        if (string.IsNullOrWhiteSpace(projectCode))
            throw new InvalidOperationException("Project code is required before submitting a child resource request.");

        if (parentUserPk <= 0)
            throw new InvalidOperationException("Parent resource user id is invalid.");

        if (string.IsNullOrWhiteSpace(requestedByUserId))
            throw new InvalidOperationException("Requester user id is required.");

        if (!int.TryParse(resource.ResourceID, out var requestedResourceId) || requestedResourceId <= 0)
            throw new InvalidOperationException("Human child resource ID must be numeric.");

        if (string.IsNullOrWhiteSpace(resource.ResourceName))
            throw new InvalidOperationException("Resource name is required.");

        if (string.IsNullOrWhiteSpace(resource.EmailID))
            throw new InvalidOperationException("Email address is required.");

        if (string.IsNullOrWhiteSpace(resource.PhoneNumber))
            throw new InvalidOperationException("Phone number is required.");

        await EnsureResourceIsNotAlreadyCreatedAsync(
            requestedResourceId,
            resource.EmailID,
            cancellationToken);

        await EnsureNoPendingRequestAsync(
            requestedResourceId,
            resource.EmailID,
            cancellationToken);

        var workflow = await _workflowService.GetActiveWorkflowAsync(FlowTypeCode);

        if (workflow is null)
            throw new InvalidOperationException("No active workflow has been configured for child resource creation.");

        if (string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
            throw new InvalidOperationException("The child resource creation workflow does not have a first approval role.");

        var requestNo = await GenerateRequestNumberAsync(cancellationToken);

        const string insertSql = """
            INSERT INTO childresourcecreationrequests
            (
                requestno,
                requestedresourceid,
                requestedresourcename,
                requestedresourcedescription,
                requestedresourcetype,
                requestedresourcecost,
                requestedresourcelocation,
                requestedresourceavailability,
                requestedresourcestatus,
                contactname,
                contactemail,
                phoneno,
                contactid,
                role,
                company,
                notes,
                maxunits,
                projectcode,
                requestedbyuserid,
                requestedbyuserpk,
                parentresourceid,
                workflowcode,
                status,
                requestremarks,
                createdatutc
            )
            VALUES
            (
                @RequestNo,
                @RequestedResourceId,
                @RequestedResourceName,
                @RequestedResourceDescription,
                @RequestedResourceType,
                @RequestedResourceCost,
                @RequestedResourceLocation,
                @RequestedResourceAvailability,
                @RequestedResourceStatus,
                @ContactName,
                @ContactEmail,
                @PhoneNo,
                @ContactId,
                @Role,
                @Company,
                @Notes,
                @MaxUnits,
                @ProjectCode,
                @RequestedByUserId,
                @RequestedByUserPk,
                @ParentResourceId,
                @WorkflowCode,
                'Pending',
                @RequestRemarks,
                UTC_TIMESTAMP()
            );
            """;

        await _db.ExecuteAsync(insertSql, new
        {
            RequestNo = requestNo,
            RequestedResourceId = requestedResourceId,
            RequestedResourceName = resource.ResourceName.Trim(),
            RequestedResourceDescription = resource.ResourceDescription?.Trim() ?? string.Empty,
            RequestedResourceType = "Human",
            RequestedResourceCost = resource.ResourceCost,
            RequestedResourceLocation = resource.ResourceLocation?.Trim() ?? string.Empty,
            RequestedResourceAvailability = resource.ResourceAvailability?.Trim() ?? "Available",
            RequestedResourceStatus = resource.ResourceStatus?.Trim() ?? "Active",
            ContactName = string.IsNullOrWhiteSpace(resource.ContactName)
                ? resource.ResourceName.Trim()
                : resource.ContactName.Trim(),
            ContactEmail = resource.EmailID.Trim(),
            PhoneNo = resource.PhoneNumber.Trim(),
            ContactId = resource.ContactId?.Trim() ?? resource.ResourceID.Trim(),
            Role = resource.Role?.Trim() ?? "Resource",
            Company = resource.Company?.Trim() ?? string.Empty,
            Notes = resource.Notes?.Trim() ?? string.Empty,
            MaxUnits = resource.MaxUnits <= 0 ? 1 : resource.MaxUnits,
            ProjectCode = projectCode.Trim(),
            RequestedByUserId = requestedByUserId.Trim(),
            RequestedByUserPk = parentUserPk,
            ParentResourceId = parentUserPk,
            WorkflowCode = workflow.WorkflowCode,
            RequestRemarks = resource.Notes?.Trim() ?? string.Empty
        }, cancellationToken: cancellationToken);

        await _pendingApprovalService.AddAsync(new PendingApprovalModel
        {
            Module = ModuleName,
            RefNo = requestNo,
            RoleCode = workflow.FirstRoleCode,
            WorkflowCode = workflow.WorkflowCode,
            SenderCode = requestedByUserId.Trim(),
            ResourceId = requestedResourceId,
            SubModule = SubModuleName
        });

        await InsertWorkflowTrailAsync(
            requestNo,
            requestedResourceId,
            workflow.WorkflowCode,
            requestedByUserId,
            action: "0",
            level: 0,
            roleCode: requestedByUserId,
            comment: "Child human resource creation request submitted.",
            cancellationToken);

        _logger.LogInformation(
            "Child human resource creation request submitted. RequestNo: {RequestNo}, ResourceId: {ResourceId}, RequestedBy: {RequestedBy}",
            requestNo,
            requestedResourceId,
            requestedByUserId);

        return ResourceProvisioningResult.SubmittedForApproval(
            requestNo,
            requestedResourceId,
            $"Child human resource request {requestNo} has been submitted for approval.");
    }

    private async Task<string> GenerateRequestNumberAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT requestno
            FROM childresourcecreationrequests
            WHERE requestno REGEXP '^CR[0-9]+$'
            ORDER BY CAST(SUBSTRING(requestno, 3) AS UNSIGNED) DESC
            LIMIT 1;
            """;

        var last = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        var next = 1;

        if (!string.IsNullOrWhiteSpace(last) &&
            last.Length > 2 &&
            int.TryParse(last[2..], out var lastNo))
        {
            next = lastNo + 1;
        }

        return $"CR{next:D5}";
    }

    private async Task EnsureResourceIsNotAlreadyCreatedAsync(
        int resourceId,
        string email,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM resources
            WHERE resourceid = @ResourceId;

            SELECT COUNT(1)
            FROM users
            WHERE userid = @UserId
               OR email = @Email;
            """;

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

    private async Task EnsureNoPendingRequestAsync(
        int resourceId,
        string email,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(1)
            FROM childresourcecreationrequests
            WHERE status = 'Pending'
              AND (
                    requestedresourceid = @ResourceId
                    OR LOWER(contactemail) = LOWER(@Email)
                  );
            """;

        var count = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                ResourceId = resourceId,
                Email = email.Trim()
            },
            cancellationToken: cancellationToken);

        if (count > 0)
            throw new InvalidOperationException("There is already a pending child resource request with this ID or email.");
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
            Comment = comment,
            Level = level.ToString(),
            RoleName = roleCode,
            RoleCode = roleCode
        }, cancellationToken: cancellationToken);
    }
}