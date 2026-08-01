using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public class ResourceOnboardingApprovalService : IResourceOnboardingApprovalService
{
    private const string ModuleName = "staffonboarding";
    private const string SubModuleName = "Resource";

    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    private readonly ILogger<ResourceOnboardingApprovalService> _logger;
    private readonly IOnlineUserActionRightsService _rightsService;
    public ResourceOnboardingApprovalService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService, IOnlineUserActionRightsService rightsService,
        ILogger<ResourceOnboardingApprovalService> logger)
    {
        _db = db;
        _currentUserService = currentUserService;
        _workflowService = workflowService;
        _pendingApprovalService = pendingApprovalService;
        _logger = logger; _rightsService = rightsService;
    }

    public async Task<IReadOnlyList<ResourceOnboardingApprovalListItem>> GetPendingForCurrentApproverAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var canApprove = await _rightsService.HasPermissionAsync(currentUser.UserId,"resourceonboarding",UserAccessRight.Approve,cancellationToken);
        if (!canApprove)
            return Array.Empty<ResourceOnboardingApprovalListItem>();
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        const string sql = """
            SELECT
                pa.refno AS RequestNo,
                pa.resourceid AS ResourceId,
                COALESCE(tr.resourcename, r.resourcename, CONCAT('Resource ', pa.resourceid)) AS ResourceName,
                COALESCE(tr.status, 'Pending') AS Status,
                tr.requestdate AS RequestDate,
                pa.workflowcode AS WorkflowCode,
                pa.rolecode AS CurrentRoleCode,
                pa.sendercode AS SenderCode
            FROM pendingapproval pa
            LEFT JOIN tempsresource tr
                ON tr.reqno = pa.refno
               AND tr.resourceid = pa.resourceid
            LEFT JOIN resources r
                ON r.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
            ORDER BY pa.timestamp DESC, pa.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ResourceOnboardingApprovalListItem>(
            sql,
            new
            {
                Module = ModuleName,
                SubModule = SubModuleName,
                RoleCode = currentRoleCode
            },
            cancellationToken: cancellationToken);

        _logger.LogInformation(
            "Loaded resource onboarding approvals. Approver: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
            currentUser.UserId,
            currentRoleCode,
            rows.Count());

        return rows.ToList();
    }

    public async Task<ResourceProfileView> GetReviewAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        NormalizeRequired(requestNo, nameof(requestNo));

        var profile = await LoadTempProfileAsync(requestNo, resourceId, cancellationToken);

        if (profile is null)
            throw new InvalidOperationException("The submitted resource onboarding request could not be found.");

        var education = await LoadTempEducationAsync(requestNo, resourceId, cancellationToken);
        var benevolence = await LoadTempBenevolenceAsync(requestNo, resourceId, cancellationToken);
        var statutory = await LoadTempStatutoryAsync(requestNo, resourceId, cancellationToken);

        var view = new ResourceProfileView
        {
            Profile = profile,
            EducationRecords = education,
            BenevolenceRecords = benevolence,
            StatutoryRecords = statutory,
            HasPendingApproval = true
        };

        view.Documents.AddRange(BuildDocuments(education, benevolence, statutory));

        return view;
    }

    public async Task ApproveAsync(
        ResourceOnboardingApprovalDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(decision.RequestNo, ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var workflow = await _workflowService.GetWorkflowByCodeAsync(pending.WorkflowCode);

        if (workflow is null)
            throw new InvalidOperationException("The workflow attached to this request was not found.");

        var level = await _workflowService.GetRoleLevelAsync(pending.WorkflowCode, currentRoleCode);
        var nextRoleCode = await _workflowService.GetNextRoleAsync(pending.WorkflowCode, currentRoleCode);

        await MarkTempApprovalLevelAsync(decision.RequestNo, decision.ResourceId, level, approved: true, cancellationToken);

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
            await FinalizeApprovedRequestAsync(decision.RequestNo, decision.ResourceId, cancellationToken);
        }

        _logger.LogInformation(
            "Resource onboarding approved. RequestNo: {RequestNo}, ResourceId: {ResourceId}, Approver: {Approver}, CurrentRole: {RoleCode}, NextRole: {NextRole}",
            decision.RequestNo,
            decision.ResourceId,
            currentUser.UserId,
            currentRoleCode,
            nextRoleCode ?? "FINAL");
    }

    public async Task RejectAsync(
        ResourceOnboardingApprovalDecision decision,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(decision);

        if (string.IsNullOrWhiteSpace(decision.Comment))
            throw new ArgumentException("A rejection comment is required.", nameof(decision.Comment));

        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(decision.RequestNo, ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This request is no longer pending approval.");

        if (!string.Equals(pending.RoleCode, currentRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("This request has not reached your approval level.");

        var level = await _workflowService.GetRoleLevelAsync(pending.WorkflowCode, currentRoleCode);

        await MarkTempApprovalLevelAsync(decision.RequestNo, decision.ResourceId, level, approved: false, cancellationToken);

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

        await MarkRejectedAsync(decision.RequestNo, decision.ResourceId, cancellationToken);

        _logger.LogInformation(
            "Resource onboarding rejected. RequestNo: {RequestNo}, ResourceId: {ResourceId}, Approver: {Approver}, RoleCode: {RoleCode}",
            decision.RequestNo,
            decision.ResourceId,
            currentUser.UserId,
            currentRoleCode);
    }

    private async Task<ResourceOnboardingProfile?> LoadTempProfileAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                resourceid AS ResourceId,
                resourcename AS ResourceName,
                contactemail AS ContactEmail,
                phoneno AS PhoneNo,
                address AS Address,
                nationality AS Nationality,
                emergencyfullname AS EmergencyFullName,
                emergencyemail AS EmergencyEmail,
                emergencytel AS EmergencyTel,
                emergencyrelationship AS EmergencyRelationship,
                emergencyaddress AS EmergencyAddress,
                emergencycountry AS EmergencyCountry,
                emergencycity AS EmergencyCity,
                kinfullname AS KinFullName,
                kinemail AS KinEmail,
                kintel AS KinTel,
                kinrelationship AS KinRelationship,
                kinaddress AS KinAddress,
                kinstreet AS KinStreet,
                kincountry AS KinCountry,
                kincity AS KinCity,
                picture AS Picture,
                picturecontenttype AS PictureContentType,
                status AS Progress
            FROM tempsresource
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
            ORDER BY autonumber DESC
            LIMIT 1;
            """;

        var profile = await _db.QueryFirstOrDefaultAsync<ResourceOnboardingProfile>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        if (profile is not null)
        {
            profile.Email = profile.ContactEmail;
            profile.Tel = profile.PhoneNo;
        }

        return profile;
    }

    private async Task<List<ResourceEducationRequest>> LoadTempEducationAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                educationlevelcode AS EducationLevelCode,
                COALESCE(educationlevelname, educationlevename) AS EducationLevelName,
                major AS Major,
                institution AS Institution,
                datefrom AS DateFrom,
                dateto AS DateTo,
                docname AS DocumentName,
                doccontenttype AS DocumentContentType,
                doccontent AS DocumentContent
            FROM tempeducation
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
            ORDER BY autonumber;
            """;

        var rows = await _db.QueryAsync<ResourceEducationRequest>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<List<ResourceBenevolenceRequest>> LoadTempBenevolenceAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                bentype AS Type,
                fullname AS FullName,
                gender AS Gender,
                relationship AS Relationship,
                dateofbirth AS DateOfBirth,
                telephone1 AS Telephone1,
                telephone2 AS Telephone2,
                benstatus AS Status,
                nationality AS Nationality,
                physicaladdress AS PhysicalAddress,
                docname AS DocumentName,
                doccontenttype AS DocumentContentType,
                doccontent AS DocumentContent
            FROM tempbenevolence
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
            ORDER BY autonumber;
            """;

        var rows = await _db.QueryAsync<ResourceBenevolenceRequest>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<List<ResourceStatutoryRequest>> LoadTempStatutoryAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                statutorycode AS StatutoryCode,
                statutoryname AS StatutoryName,
                referencenumber AS ReferenceNumber,
                docname AS DocumentName,
                doccontenttype AS DocumentContentType,
                doccontent AS DocumentContent
            FROM tempstatutory
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
            ORDER BY autonumber;
            """;

        var rows = await _db.QueryAsync<ResourceStatutoryRequest>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task MarkTempApprovalLevelAsync(
        string requestNo,
        int resourceId,
        int level,
        bool approved,
        CancellationToken cancellationToken)
    {
        if (level is < 1 or > 5)
            throw new InvalidOperationException("Invalid approval level.");

        var value = approved ? "1" : "2";
        var column = $"level{level}role";

        var sql = $"""
            UPDATE tempsresource
            SET {column} = @Value,
                status = @Status
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            UPDATE tempeducation
            SET {column} = @Value,
                status = @Status
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            UPDATE tempbenevolence
            SET {column} = @Value,
                status = @Status
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            UPDATE tempstatutory
            SET {column} = @Value,
                status = @Status
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Value = value,
                Status = approved ? "Pending" : "Rejected",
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

        await _db.ExecuteAsync(
            sql,
            new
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
            },
            cancellationToken: cancellationToken);
    }

    private async Task FinalizeApprovedRequestAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE resources r
            INNER JOIN tempsresource t
                ON t.resourceid = r.resourceid
               AND t.reqno = @RequestNo
            SET
                r.resourcename = t.resourcename,
                r.contactemail = t.contactemail,
                r.phoneno = t.phoneno,
                r.address = t.address,
                r.nationality = t.nationality,
                r.picture = t.picture,
                r.picturecontenttype = t.picturecontenttype,
                r.progressstatus  = 'Approved',
                r.resourcestatus = 'Active'
            WHERE r.resourceid = @ResourceId;

            DELETE FROM resourceeducation WHERE resourceid = @ResourceId;
            INSERT INTO resourceeducation
            (
                resourceid,
                educationlevelcode,
                educationlevelname,
                major,
                institution,
                datefrom,
                dateto,
                docname,
                doccontenttype,
                doccontent
            )
            SELECT
                resourceid,
                educationlevelcode,
                COALESCE(educationlevelname, educationlevename),
                major,
                institution,
                datefrom,
                dateto,
                docname,
                doccontenttype,
                doccontent
            FROM tempeducation
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            DELETE FROM resourcebenevolence WHERE resourceid = @ResourceId;
            INSERT INTO resourcebenevolence
            (
                resourceid,
                bentype,
                fullname,
                gender,
                relationship,
                dateofbirth,
                telephone1,
                telephone2,
                benstatus,
                nationality,
                physicaladdress,
                docname,
                doccontenttype,
                doccontent
            )
            SELECT
                resourceid,
                bentype,
                fullname,
                gender,
                relationship,
                dateofbirth,
                telephone1,
                telephone2,
                benstatus,
                nationality,
                physicaladdress,
                docname,
                doccontenttype,
                doccontent
            FROM tempbenevolence
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            DELETE FROM resourcestatutory WHERE resourceid = @ResourceId;
            INSERT INTO resourcestatutory
            (
                resourceid,
                statutorycode,
                statutoryname,
                referencenumber,
                docname,
                doccontenttype,
                doccontent
            )
            SELECT
                resourceid,
                statutorycode,
                statutoryname,
                referencenumber,
                docname,
                doccontenttype,
                doccontent
            FROM tempstatutory
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            UPDATE tempsresource
            SET status = 'Approved'
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task MarkRejectedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            UPDATE tempsresource
            SET status = 'Rejected'
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;

            UPDATE resources
            SET progressstatus = 'Rejected'
            WHERE resourceid = @ResourceId;
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private static List<ResourceProfileDocumentView> BuildDocuments(
        IEnumerable<ResourceEducationRequest> education,
        IEnumerable<ResourceBenevolenceRequest> benevolence,
        IEnumerable<ResourceStatutoryRequest> statutory)
    {
        var documents = new List<ResourceProfileDocumentView>();

        documents.AddRange(education
            .Where(x => x.DocumentContent is { Length: > 0 })
            .Select(x => new ResourceProfileDocumentView
            {
                DocumentType = "Education",
                FileName = x.DocumentName ?? "Education Document",
                Description = $"EDUCATION - {x.EducationLevelName} - {x.Institution}",
                ContentType = x.DocumentContentType,
                Content = x.DocumentContent
            }));

        documents.AddRange(benevolence
            .Where(x => x.DocumentContent is { Length: > 0 })
            .Select(x => new ResourceProfileDocumentView
            {
                DocumentType = "Benevolence",
                FileName = x.DocumentName ?? "Benevolence Document",
                Description = $"BENEVOLENCE - {x.Type} - {x.FullName}",
                ContentType = x.DocumentContentType,
                Content = x.DocumentContent
            }));

        documents.AddRange(statutory
            .Where(x => x.DocumentContent is { Length: > 0 })
            .Select(x => new ResourceProfileDocumentView
            {
                DocumentType = "Statutory",
                FileName = x.DocumentName ?? "Statutory Document",
                Description = $"STATUTORY - {x.StatutoryName} - {x.ReferenceNumber}",
                ContentType = x.DocumentContentType,
                Content = x.DocumentContent
            }));

        return documents;
    }

    private async Task<CurrentUserContext> GetRequiredCurrentUserAsync(CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        return currentUser;
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value.Trim();
    }
    public async Task<IReadOnlyList<ResourceOnboardingApprovalListItem>> GetOnboardingsForCurrentApproverAsync(
    CancellationToken cancellationToken = default)
    {
        var currentUser = await GetRequiredCurrentUserAsync(cancellationToken);
        var currentRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        if (string.IsNullOrWhiteSpace(currentRoleCode))
            return Array.Empty<ResourceOnboardingApprovalListItem>();

        const string sql = """
        SELECT DISTINCT
            tr.reqno AS RequestNo,
            tr.resourceid AS ResourceId,
            COALESCE(tr.resourcename, r.resourcename, CONCAT('Resource ', tr.resourceid)) AS ResourceName,
            CASE
                WHEN tr.status IN ('1', 'Approved') THEN 'Approved'
                WHEN tr.status IN ('2', 'Rejected') THEN 'Rejected'
                ELSE 'Pending'
            END AS Status,
            tr.requestdate AS RequestDate,
            tr.workflowcode AS WorkflowCode,
            @CurrentRoleCode AS CurrentRoleCode,
            tr.preparedby AS SenderCode
        FROM tempsresource tr
        LEFT JOIN resources r
            ON r.resourceid = tr.resourceid
        INNER JOIN workflowtrail wt
            ON wt.reqno = tr.reqno
           AND wt.resourceid = tr.resourceid
           AND wt.workflowcode = tr.workflowcode
        WHERE wt.rolecode = @CurrentRoleCode
          AND wt.action IN ('1', '2')
          AND tr.workflowcode IS NOT NULL
          AND tr.workflowcode <> ''
        ORDER BY tr.requestdate DESC, tr.autonumber DESC;
        """;

        var rows = await _db.QueryAsync<ResourceOnboardingApprovalListItem>(
            sql,
            new
            {
                CurrentRoleCode = currentRoleCode
            },
            cancellationToken: cancellationToken);

        _logger.LogInformation(
            "Loaded actioned resource onboardings. UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
            currentUser.UserId,
            currentRoleCode,
            rows.Count());

        return rows.ToList();
    }
    public async Task<IReadOnlyList<ResourceWorkflowTrailItem>> GetWorkflowTrailAsync(string requestNo,int resourceId,string workflowCode,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(requestNo))
            throw new ArgumentException("Request number is required.", nameof(requestNo));

        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        if (string.IsNullOrWhiteSpace(workflowCode))
            throw new ArgumentException("Workflow code is required.", nameof(workflowCode));

        const string sql = """
        WITH workflow_roles AS
        (
            SELECT workflowcode, 1 AS levelno, level1role AS rolecode
            FROM workflow
            WHERE workflowcode = @WorkflowCode AND COALESCE(level1role, '') <> ''

            UNION ALL

            SELECT workflowcode, 2 AS levelno, level2role AS rolecode
            FROM workflow
            WHERE workflowcode = @WorkflowCode AND COALESCE(level2role, '') <> ''

            UNION ALL

            SELECT workflowcode, 3 AS levelno, level3role AS rolecode
            FROM workflow
            WHERE workflowcode = @WorkflowCode AND COALESCE(level3role, '') <> ''

            UNION ALL

            SELECT workflowcode, 4 AS levelno, level4role AS rolecode
            FROM workflow
            WHERE workflowcode = @WorkflowCode AND COALESCE(level4role, '') <> ''

            UNION ALL

            SELECT workflowcode, 5 AS levelno, level5role AS rolecode
            FROM workflow
            WHERE workflowcode = @WorkflowCode AND COALESCE(level5role, '') <> ''
        ),

        requester AS
        (
            SELECT
                tr.reqno AS RequestNo,
                tr.resourceid AS ResourceId,
                COALESCE(r.resourcename, tr.resourcename, CONCAT('Resource ', tr.resourceid)) AS DisplayName,
                'REQUESTER' AS RoleCode,
                'Requester' AS RoleName,
                0 AS Level,
                'Submitted' AS Response,
                tr.requestdate AS ActionTime,
                '' AS Comment,
                1 AS IsRequester,
                1 AS HasActioned
            FROM tempsresource tr
            LEFT JOIN resources r
                ON r.resourceid = tr.resourceid
            WHERE tr.reqno = @RequestNo
              AND tr.resourceid = @ResourceId
            LIMIT 1
        ),

        approvers AS
        (
            SELECT
                @RequestNo AS RequestNo,
                @ResourceId AS ResourceId,
                COALESCE(u.username, u.fullname, wt.appcode, '-') AS DisplayName,
                wr.rolecode AS RoleCode,
                COALESCE(ar.roledsc, wr.rolecode) AS RoleName,
                wr.levelno AS Level,

                CASE
                    WHEN wt.action = '1' THEN 'Approved'
                    WHEN wt.action = '2' THEN 'Rejected'
                    ELSE 'Not Approved'
                END AS Response,

                wt.actiontime AS ActionTime,
                COALESCE(wt.comment, '') AS Comment,
                0 AS IsRequester,

                CASE
                    WHEN wt.action IN ('1', '2') THEN 1
                    ELSE 0
                END AS HasActioned

            FROM workflow_roles wr

            LEFT JOIN workflowtrail wt
                ON wt.workflowcode = wr.workflowcode
               AND wt.reqno = @RequestNo
               AND wt.resourceid = @ResourceId
               AND wt.rolecode = wr.rolecode

            LEFT JOIN workflowroles ar
                ON ar.rolecode = wr.rolecode

            LEFT JOIN users u
                ON u.userid = wt.appcode
        )

        SELECT *
        FROM requester

        UNION ALL

        SELECT *
        FROM approvers

        ORDER BY Level;
        """;

        var rows = await _db.QueryAsync<ResourceWorkflowTrailItem>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId,
                WorkflowCode = workflowCode.Trim()
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
}