using SmartHouse.Modules.Approval.Interface;
using SmartHouse.Modules.Approval.Model;
using SmartHouse.Modules.Approval.Service;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Modules.Workflow.Model;
using SmartHouse.Modules.Workflow.Service;
using SmartHouse.Pages.Projectinitialization.Resources.Dtos;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;
namespace SmartHouse.Pages.Projectinitialization.Resources.Services;
public sealed class ResourceOnboardingService : IResourceOnboardingService
{
    private const string FlowTypeCode = "selfonboarding";
    private const string ModuleName = "staffonboarding";
    private readonly IResourceOnboardingNotificationService _notificationService;
    private const string ResourceMasterTable = "resources";
    private const string ResourceTempTable = "tempsresource";
    private const string EducationTempTable = "tempeducation";
    private const string BenevolenceTempTable = "tempbenevolence";
    private const string StatutoryTempTable = "tempstatutory";
    private const string WorkflowTable = "workflow";
    private const string PendingApprovalTable = "pendingapproval";
    private const string WorkflowTrailTable = "workflowtrail";
    private const string ResourceApproverTraceTable = "resourceapprovertrace";
    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<ResourceOnboardingService> _logger;
    private readonly IWorkflowService _workflowService;
    private readonly IPendingApprovalService _pendingApprovalService;
    public ResourceOnboardingService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IWorkflowService workflowService,
        IPendingApprovalService pendingApprovalService, IResourceOnboardingNotificationService notificationService,
        ILogger<ResourceOnboardingService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _notificationService = notificationService ?? throw new ArgumentNullException(nameof(notificationService));
        _pendingApprovalService = pendingApprovalService ?? throw new ArgumentNullException(nameof(pendingApprovalService));
    }

    public async Task<ResourceOnboardingProfile?> GetCurrentUserProfileAsync()
    {
        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            throw new InvalidOperationException("Current user id must be numeric because it links to resources.resourceid.");

        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                projectcode AS ProjectCode,
                resourceid AS ResourceId,
                resourcename AS ResourceName,
                resourcedescription AS ResourceDescription,
                resourcecost AS ResourceCost,
                resourcelocation AS ResourceLocation,
                resourcetype AS ResourceType,
                resourceavailability AS ResourceAvailability,
                resourcestatus AS ResourceStatus,
                contactname AS ContactName,
                contactemail AS ContactEmail,
                phoneno AS PhoneNo,
                contactid AS ContactId,
                role AS Role,
                company AS Company,
                notes AS Notes,
                maxunits AS MaxUnits,
                progress AS Progress,
            progressstatus AS Progressstatus
            FROM resources
            WHERE resourceid = @ResourceId
            LIMIT 1;
            """;

        var profile = await _db.QueryFirstOrDefaultAsync<ResourceOnboardingProfile>(
            sql,
            new { ResourceId = resourceId });

        if (profile is null)
            return null;

        profile.UserId = currentUser.UserId;
        profile.Email = profile.ContactEmail;
        profile.Tel = profile.PhoneNo;
        profile.CompanyCode = currentUser.CompanyCode;
        profile.DatabaseCode = currentUser.DatabaseCode;
        profile.AppCode = currentUser.AppCode;
        profile.Status = ResolveStatus(profile.Progressstatus);

        return profile;
    }

    public async Task<ResourceOnboardingReview?> GetPendingOnboardingAsync(int resourceId)
    {
        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        const string headerSql = """
            SELECT
                reqno AS RequestNo,
                resourceid AS ResourceId,
                resourcename AS ResourceName,
                status AS Status,
                workflowcode AS WorkflowCode,
                requestdate AS RequestDate
            FROM tempsresource
            WHERE resourceid = @ResourceId
              AND status IN ('Draft', '0')
            ORDER BY requestdate DESC
            LIMIT 1;
            """;

        var review = await _db.QueryFirstOrDefaultAsync<ResourceOnboardingReview>(
            headerSql,
            new { ResourceId = resourceId });

        if (review is null)
            return null;

        review.Profile = await LoadTempProfileAsync(review.RequestNo, resourceId)
                         ?? new ResourceOnboardingProfile { ResourceId = resourceId };

        review.EducationRecords = (await LoadTempEducationAsync(review.RequestNo, resourceId)).ToList();
        review.BenevolenceRecords = (await LoadTempBenevolenceAsync(review.RequestNo, resourceId)).ToList();
        review.StatutoryRecords = (await LoadTempStatutoryAsync(review.RequestNo, resourceId)).ToList();

        return review;
    }

    public async Task<string> GenerateRequestNumberAsync()
    {
        const string sql = """
            SELECT reqno
            FROM tempsresource
            WHERE reqno REGEXP '^[0-9]+$'
            ORDER BY CAST(reqno AS UNSIGNED) DESC
            LIMIT 1;
            """;

        var lastRequestNo = await _db.QueryFirstOrDefaultAsync<string>(sql, new { });

        var nextNumber = 1;

        if (!string.IsNullOrWhiteSpace(lastRequestNo) &&
            int.TryParse(lastRequestNo, out var lastNumeric))
        {
            nextNumber = lastNumeric + 1;
        }

        return nextNumber.ToString("D4");
    }

    public async Task SaveDraftAsync(ResourceOnboardingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var currentUser = await GetAuthenticatedUserAsync();
        NormalizeAndValidateRequest(request, currentUser);

        if (string.IsNullOrWhiteSpace(request.RequestNo))
            request.RequestNo = await GenerateRequestNumberAsync();

        await DeleteDraftRowsAsync(request.RequestNo, GetRequiredResourceId(request));

        await InsertPersonalTempAsync(request, status: "Draft", currentUser);
        await InsertEducationTempAsync(request, currentUser);
        await InsertBenevolenceTempAsync(request, currentUser);
        await InsertStatutoryTempAsync(request, currentUser);

        _logger.LogInformation(
            "Resource onboarding draft saved. ResourceId: {ResourceId}, RequestNo: {RequestNo}",
            request.Profile.ResourceId,
            request.RequestNo);
    }

    public async Task<WorkflowSubmissionResult> SubmitOnboardingAsync(ResourceOnboardingRequest request)
    {
        ArgumentNullException.ThrowIfNull(request);

        var currentUser = await GetAuthenticatedUserAsync();
        NormalizeAndValidateRequest(request, currentUser);

        var resourceId = GetRequiredResourceId(request);

        if (await HasPendingApprovalAsync(resourceId))
        {
            return WorkflowSubmissionResult.Failed(
                "This resource already has a pending onboarding request awaiting approval.");
        }

        var workflow = await _workflowService.GetActiveWorkflowAsync(FlowTypeCode);

        if (workflow is null)
        {
            return WorkflowSubmissionResult.Failed(
                "No active workflow has been configured for self onboarding.");
        }

        if (string.IsNullOrWhiteSpace(workflow.FirstRoleCode))
        {
            return WorkflowSubmissionResult.Failed(
                "The configured self-onboarding workflow does not have a first approval role.");
        }

        if (string.IsNullOrWhiteSpace(request.RequestNo))
            request.RequestNo = await GenerateRequestNumberAsync();

        request.WorkflowCode = workflow.WorkflowCode;

        await RunSubmitStageAsync(
            "DeleteDraftRows",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => DeleteDraftRowsAsync(request.RequestNo, resourceId));

        await RunSubmitStageAsync(
            "InsertPersonalTemp",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertPersonalTempAsync(request, status: "0", currentUser, workflow.WorkflowCode));

        await RunSubmitStageAsync(
            "InsertEducationTemp",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertEducationTempAsync(request, currentUser));

        await RunSubmitStageAsync(
            "InsertBenevolenceTemp",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertBenevolenceTempAsync(request, currentUser));

        await RunSubmitStageAsync(
            "InsertStatutoryTemp",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertStatutoryTempAsync(request, currentUser));

        await RunSubmitStageAsync(
            "InsertResourceApproverTrace",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertResourceApproverTraceAsync(
                request.RequestNo,
                resourceId,
                currentUser.UserId,
                workflow.WorkflowCode));

        await RunSubmitStageAsync(
            "PendingApprovalService.Add",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => _pendingApprovalService.AddAsync(new PendingApprovalModel
            {
                Module = ModuleName,
                RefNo = request.RequestNo,
                RoleCode = workflow.FirstRoleCode,
                WorkflowCode = workflow.WorkflowCode,
                SenderCode = currentUser.UserId,
                ResourceId = resourceId,
                SubModule = "Resource"
            }));
        await RunSubmitStageAsync(
            "InsertWorkflowTrail",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => InsertWorkflowTrailAsync(
                request.RequestNo,
                resourceId,
                workflow.WorkflowCode,
                currentUser.UserId,
                action: "0",
                level: 0,
                roleName: "Applicant",
                rolecode: currentUser.UserId,
                comment: request.Remarks));

        await RunSubmitStageAsync(
            "MarkResourceProgress",
            request.RequestNo,
            resourceId,
            workflow.WorkflowCode,
            () => MarkResourceProgressAsync(resourceId, "Submitted"));
        await NotifySafelyAsync("NotifyFirstApprover",request.RequestNo,resourceId,workflow.WorkflowCode,() => _notificationService.NotifyApproverAsync(workflow.FirstRoleCode,request.RequestNo,resourceId,workflow.WorkflowCode));
        _logger.LogInformation(
            "Resource onboarding submitted. ResourceId: {ResourceId}, RequestNo: {RequestNo}, WorkflowCode: {WorkflowCode}",
            resourceId,
            request.RequestNo,
            workflow.WorkflowCode);

        return WorkflowSubmissionResult.Success(
            request.RequestNo,
            workflow.WorkflowCode,
            "Resource onboarding submitted successfully.");
    }
    private async Task InsertResourceApproverTraceAsync(
    string requestNo,
    int resourceId,
    string preparedBy,
    string workflowCode)
    {
        const string sql = """
        INSERT INTO resourceapprovertrace
        (
            reqno,
            resourceid,
            requestdate,
            approved,
            preparedby,
            workflowcode
        )
        VALUES
        (
            @RequestNo,
            @ResourceId,
            UTC_TIMESTAMP(),
            0,
            @PreparedBy,
            @WorkflowCode
        )
        ON DUPLICATE KEY UPDATE
            approved = 0,
            approvaldate = NULL,
            preparedby = @PreparedBy,
            workflowcode = @WorkflowCode,
            requestdate = UTC_TIMESTAMP();
        """;

        await _db.ExecuteAsync(sql, new
        {
            RequestNo = requestNo,
            ResourceId = resourceId,
            PreparedBy = preparedBy,
            WorkflowCode = workflowCode
        });
    }
    public async Task<bool> UserCanApproveAsync(string requestNo)
    {
        var normalizedRequestNo = NormalizeRequired(requestNo, nameof(requestNo));

        var currentUser = await GetAuthenticatedUserAsync();
        var userRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var pending = await _pendingApprovalService.GetCurrentAsync(
            normalizedRequestNo,
            ModuleName);

        if (pending is null)
            return false;

        if (!string.Equals(pending.RoleCode, userRoleCode, StringComparison.OrdinalIgnoreCase))
            return false;

        return await _workflowService.WorkflowContainsRoleAsync(
            pending.WorkflowCode,
            userRoleCode);
    }
    public async Task ApproveAsync(string requestNo, string remarks)
    {
        var normalizedRequestNo = NormalizeRequired(requestNo, nameof(requestNo));
        var currentUser = await GetAuthenticatedUserAsync();
        var userRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var runtime = await LoadWorkflowRuntimeAsync(normalizedRequestNo);

        var pending = await _pendingApprovalService.GetCurrentAsync(
            normalizedRequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This onboarding request has no pending approval.");

        if (!string.Equals(pending.RoleCode, userRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("You are not the current approver for this request.");

        var currentLevel = await _workflowService.GetRoleLevelAsync(
            runtime.WorkflowCode,
            userRoleCode);

        var nextRoleCode = await _workflowService.GetNextRoleAsync(
            runtime.WorkflowCode,
            userRoleCode);

        await UpdateApprovalLevelAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            currentLevel,
            "1");

        await InsertWorkflowTrailAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            runtime.WorkflowCode,
            currentUser.UserId,
            action: "1",
            level: currentLevel,
            roleName: userRoleCode,
            rolecode: userRoleCode,
            comment: remarks);

        await _pendingApprovalService.MoveAsync(
            normalizedRequestNo,
            ModuleName,
            runtime.WorkflowCode,
            userRoleCode,
            nextRoleCode,
            runtime.PreparedBy,
            runtime.ResourceId,
            "Resource");

        if (string.IsNullOrWhiteSpace(nextRoleCode))
        {
            await MarkTempRequestStatusAsync(normalizedRequestNo, runtime.ResourceId, "1");
            await UpdateResourceApproverTraceAsync(normalizedRequestNo,runtime.ResourceId,approved: 1);
            await PromoteApprovedDataAsync(normalizedRequestNo);
            await MarkResourceProgressAsync(runtime.ResourceId, "Approved");
            await NotifySafelyAsync("NotifyRequesterApproved",normalizedRequestNo,runtime.ResourceId,runtime.WorkflowCode,
            () => _notificationService.NotifyRequesterApprovedAsync(
                normalizedRequestNo,
                runtime.ResourceId));
            _logger.LogInformation(
                "Resource onboarding fully approved. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                normalizedRequestNo,
                runtime.ResourceId);
        }
        else
        {
            await MarkTempRequestStatusAsync(normalizedRequestNo, runtime.ResourceId, "0");
            await NotifySafelyAsync("NotifyNextApprover",normalizedRequestNo,runtime.ResourceId,runtime.WorkflowCode,
            () => _notificationService.NotifyApproverAsync(
                nextRoleCode,
                normalizedRequestNo,
                runtime.ResourceId,
                runtime.WorkflowCode));
            _logger.LogInformation(
                "Resource onboarding approved at level {Level}. Moved to next role {NextRole}. RequestNo: {RequestNo}",
                currentLevel,
                nextRoleCode,
                normalizedRequestNo);
        }
    }
    public async Task RejectAsync(string requestNo, string remarks)
    {
        var normalizedRequestNo = NormalizeRequired(requestNo, nameof(requestNo));
        var currentUser = await GetAuthenticatedUserAsync();
        var userRoleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

        var runtime = await LoadWorkflowRuntimeAsync(normalizedRequestNo);

        var pending = await _pendingApprovalService.GetCurrentAsync(
            normalizedRequestNo,
            ModuleName);

        if (pending is null)
            throw new InvalidOperationException("This onboarding request has no pending approval.");

        if (!string.Equals(pending.RoleCode, userRoleCode, StringComparison.OrdinalIgnoreCase))
            throw new UnauthorizedAccessException("You are not the current approver for this request.");

        var currentLevel = await _workflowService.GetRoleLevelAsync(
            runtime.WorkflowCode,
            userRoleCode);

        await UpdateApprovalLevelAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            currentLevel,
            "2");

        await MarkTempRequestStatusAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            "2");

        await InsertWorkflowTrailAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            runtime.WorkflowCode,
            currentUser.UserId,
            action: "2",
            level: currentLevel,
            roleName: userRoleCode,
            rolecode: userRoleCode,
            comment: remarks);

        await _pendingApprovalService.MoveAsync(
            normalizedRequestNo,
            ModuleName,
            runtime.WorkflowCode,
            userRoleCode,
            null,
            runtime.PreparedBy,
            runtime.ResourceId,
            "Resource");
        await UpdateResourceApproverTraceAsync(
            normalizedRequestNo,
            runtime.ResourceId,
            approved: 2);
        await MarkResourceProgressAsync(runtime.ResourceId, "Rejected");
        await NotifySafelyAsync("NotifyRequesterRejected",normalizedRequestNo,runtime.ResourceId,runtime.WorkflowCode,
            () => _notificationService.NotifyRequesterRejectedAsync(
                normalizedRequestNo,
                runtime.ResourceId,
                remarks));
        _logger.LogInformation(
            "Resource onboarding rejected. RequestNo: {RequestNo}, ResourceId: {ResourceId}, RejectedBy: {RejectedBy}",
            normalizedRequestNo,
            runtime.ResourceId,
            currentUser.UserId);
    }
    private async Task UpdateResourceApproverTraceAsync(
    string requestNo,
    int resourceId,
    int approved)
    {
        const string sql = """
        UPDATE resourceapprovertrace
        SET
            approved = @Approved,
            approvaldate = CURDATE()
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        await _db.ExecuteAsync(sql, new
        {
            RequestNo = requestNo,
            ResourceId = resourceId,
            Approved = approved
        });
    }
    public async Task PromoteApprovedDataAsync(string requestNo)
    {
        var normalizedRequestNo = NormalizeRequired(requestNo, nameof(requestNo));

        var header = await LoadApprovedTempHeaderAsync(normalizedRequestNo);

        if (header is null)
            throw new InvalidOperationException("Approved onboarding request was not found.");

        await PromotePersonalAsync(normalizedRequestNo, header.ResourceId);
        await PromoteEducationAsync(normalizedRequestNo, header.ResourceId);
        await PromoteBenevolenceAsync(normalizedRequestNo, header.ResourceId);
        await PromoteStatutoryAsync(normalizedRequestNo, header.ResourceId);

        await MarkTempRequestStatusAsync(
            normalizedRequestNo,
            header.ResourceId,
            "Approved");

        await MarkResourceProgressAsync(
            header.ResourceId,
            "Approved");

        _logger.LogInformation(
            "Approved onboarding data promoted successfully. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
            normalizedRequestNo,
            header.ResourceId);
    }
    private async Task<WorkflowRuntimeContext> LoadWorkflowRuntimeAsync(string requestNo)
    {
        const string sql = """
        SELECT
            reqno AS RequestNo,
            resourceid AS ResourceId,
            workflowcode AS WorkflowCode,
            preparedby AS PreparedBy,
            status AS Status
        FROM tempsresource
        WHERE reqno = @RequestNo
        ORDER BY requestdate DESC
        LIMIT 1;
        """;

        var runtime = await _db.QueryFirstOrDefaultAsync<WorkflowRuntimeContext>(
            sql,
            new { RequestNo = requestNo });

        if (runtime is null)
            throw new InvalidOperationException($"Onboarding request '{requestNo}' was not found.");

        if (string.IsNullOrWhiteSpace(runtime.WorkflowCode))
            throw new InvalidOperationException("This onboarding request does not have a workflow code.");

        return runtime;
    }
    private async Task UpdateApprovalLevelAsync(
    string requestNo,
    int resourceId,
    int level,
    string value)
    {
        if (level is < 1 or > 5)
            throw new ArgumentOutOfRangeException(nameof(level));

        var levelColumn = $"level{level}role";

        var sql = $"""
        UPDATE tempsresource
        SET {levelColumn} = @Value
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                Value = value,
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }
    private async Task MarkTempRequestStatusAsync(
    string requestNo,
    int resourceId,
    string status)
    {
        const string updatePersonal = """
        UPDATE tempsresource
        SET status = @Status
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        const string updateEducation = """
        UPDATE tempeducation
        SET status = @Status
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        const string updateBenevolence = """
        UPDATE tempbenevolence
        SET status = @Status
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        const string updateStatutory = """
        UPDATE tempstatutory
        SET status = @Status
        WHERE reqno = @RequestNo
          AND resourceid = @ResourceId;
        """;

        var parameters = new
        {
            Status = status,
            RequestNo = requestNo,
            ResourceId = resourceId
        };

        await _db.ExecuteAsync(updatePersonal, parameters);
        await _db.ExecuteAsync(updateEducation, parameters);
        await _db.ExecuteAsync(updateBenevolence, parameters);
        await _db.ExecuteAsync(updateStatutory, parameters);
    }
    private async Task<WorkflowRuntimeContext?> LoadApprovedTempHeaderAsync(string requestNo)
    {
        const string sql = """
        SELECT
            reqno AS RequestNo,
            resourceid AS ResourceId,
            workflowcode AS WorkflowCode,
            preparedby AS PreparedBy,
            status AS Status
        FROM tempsresource
        WHERE reqno = @RequestNo
          AND status IN ('1', 'Approved')
        ORDER BY requestdate DESC
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<WorkflowRuntimeContext>(
            sql,
            new { RequestNo = requestNo });
    }
    private async Task PromotePersonalAsync(string requestNo, int resourceId)
    {
        const string sql = """
        UPDATE resources r
        INNER JOIN tempsresource t
            ON t.resourceid = r.resourceid
        SET
            r.resourcename = t.resourcename,
            r.contactname = t.resourcename,
            r.contactemail = t.contactemail,
            r.phoneno = t.phoneno,
            r.progressstatus = 'Approved'
        WHERE t.reqno = @RequestNo
          AND t.resourceid = @ResourceId;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }
    private async Task PromoteEducationAsync(string requestNo, int resourceId)
    {
        const string deleteExisting = """
        DELETE FROM resourceeducation
        WHERE resourceid = @ResourceId;
        """;

        const string insertApproved = """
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
            educationlevelname,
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
        """;

        await _db.ExecuteAsync(deleteExisting, new { ResourceId = resourceId });
        await _db.ExecuteAsync(insertApproved, new { RequestNo = requestNo, ResourceId = resourceId });
    }
    private async Task PromoteBenevolenceAsync(string requestNo, int resourceId)
    {
        const string deleteExisting = """
        DELETE FROM resourcebenevolence
        WHERE resourceid = @ResourceId;
        """;

        const string insertApproved = """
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
        """;

        await _db.ExecuteAsync(deleteExisting, new { ResourceId = resourceId });
        await _db.ExecuteAsync(insertApproved, new { RequestNo = requestNo, ResourceId = resourceId });
    }
    private async Task PromoteStatutoryAsync(string requestNo, int resourceId)
    {
        const string deleteExisting = """
        DELETE FROM resourcestatutory
        WHERE resourceid = @ResourceId;
        """;

        const string insertApproved = """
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
        """;

        await _db.ExecuteAsync(deleteExisting, new { ResourceId = resourceId });
        await _db.ExecuteAsync(insertApproved, new { RequestNo = requestNo, ResourceId = resourceId });
    }
    private sealed class WorkflowRuntimeContext
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string WorkflowCode { get; set; } = string.Empty;
        public string PreparedBy { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
    }
    public async Task<bool> HasPendingApprovalAsync(int resourceId)
    {
        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        const string sql = """
            SELECT COUNT(1)
            FROM pendingapproval
            WHERE resourceid = @ResourceId
              AND module = @Module;
            """;

        var count = await _db.ExecuteScalarAsync<int>(
            sql,
            new
            {
                ResourceId = resourceId,
                Module = ModuleName
            });

        return count > 0;
    }

    public async Task<bool> IsOnboardingCompletedAsync(int resourceId)
    {
        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        const string sql = """
        SELECT progressstatus
        FROM resources
        WHERE resourceid = @ResourceId
        LIMIT 1;
        """;

        var progressStatus = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { ResourceId = resourceId });

        _logger.LogInformation(
            "ONBOARDING CHECK: ResourceId={ResourceId}, ProgressStatus='{ProgressStatus}'",
            resourceId,
            progressStatus ?? "NULL");

        return string.Equals(progressStatus?.Trim(), "Approved", StringComparison.OrdinalIgnoreCase)
            || string.Equals(progressStatus?.Trim(), "Active", StringComparison.OrdinalIgnoreCase);
    }

    private async Task<ResourceOnboardingProfile?> LoadTempProfileAsync(string requestNo, int resourceId)
    {
        const string sql = """
            SELECT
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
                status AS Progress,
                workflowcode AS WorkflowCode
            FROM tempsresource
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceOnboardingProfile>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }

    private async Task<IEnumerable<ResourceEducationRecord>> LoadTempEducationAsync(string requestNo, int resourceId)
    {
        const string sql = """
            SELECT
                educationlevelcode AS EducationLevelCode,
                educationlevelname AS EducationLevelName,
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

        return await _db.QueryAsync<ResourceEducationRecord>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }

    private async Task<IEnumerable<ResourceBenevolenceRecord>> LoadTempBenevolenceAsync(string requestNo, int resourceId)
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

        return await _db.QueryAsync<ResourceBenevolenceRecord>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }

    private async Task<IEnumerable<ResourceStatutoryRecord>> LoadTempStatutoryAsync(string requestNo, int resourceId)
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

        return await _db.QueryAsync<ResourceStatutoryRecord>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            });
    }

    private async Task DeleteDraftRowsAsync(string requestNo, int resourceId)
    {
        const string deleteEducation = """
            DELETE FROM tempeducation
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        const string deleteBenevolence = """
            DELETE FROM tempbenevolence
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        const string deleteStatutory = """
            DELETE FROM tempstatutory
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId;
            """;

        const string deletePersonal = """
            DELETE FROM tempsresource
            WHERE reqno = @RequestNo
              AND resourceid = @ResourceId
              AND status = 'Draft';
            """;

        var parameters = new
        {
            RequestNo = requestNo,
            ResourceId = resourceId
        };

        await _db.ExecuteAsync(deleteEducation, parameters);
        await _db.ExecuteAsync(deleteBenevolence, parameters);
        await _db.ExecuteAsync(deleteStatutory, parameters);
        await _db.ExecuteAsync(deletePersonal, parameters);
    }

    private async Task InsertPersonalTempAsync(
        ResourceOnboardingRequest request,
        string status,
        CurrentUserContext currentUser,
        string? workflowCode = null)
    {
        var profile = request.Profile;

        const string sql = """
            INSERT INTO tempsresource
            (
                reqno,
                resourceid,
                resourcename,
                contactemail,
                phoneno,
                address,
                nationality,
                emergencyfullname,
                emergencyemail,
                emergencytel,
                emergencyrelationship,
                emergencyaddress,
                emergencycountry,
                emergencycity,
                kinfullname,
                kinemail,
                kintel,
                kinrelationship,
                kinaddress,
                kinstreet,
                kincountry,
                kincity,
                picture,
                picturecontenttype,
                status,
                workflowcode,
                preparedby,
                requestdate
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @ResourceName,
                @ContactEmail,
                @PhoneNo,
                @Address,
                @Nationality,
                @EmergencyFullName,
                @EmergencyEmail,
                @EmergencyTel,
                @EmergencyRelationship,
                @EmergencyAddress,
                @EmergencyCountry,
                @EmergencyCity,
                @KinFullName,
                @KinEmail,
                @KinTel,
                @KinRelationship,
                @KinAddress,
                @KinStreet,
                @KinCountry,
                @KinCity,
                @Picture,
                @PictureContentType,
                @Status,
                @WorkflowCode,
                @PreparedBy,
                UTC_TIMESTAMP()
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                request.RequestNo,
                profile.ResourceId,
                profile.ResourceName,
                profile.ContactEmail,
                profile.PhoneNo,
                profile.Address,
                profile.Nationality,
                profile.EmergencyFullName,
                profile.EmergencyEmail,
                profile.EmergencyTel,
                profile.EmergencyRelationship,
                profile.EmergencyAddress,
                profile.EmergencyCountry,
                profile.EmergencyCity,
                profile.KinFullName,
                profile.KinEmail,
                profile.KinTel,
                profile.KinRelationship,
                profile.KinAddress,
                profile.KinStreet,
                profile.KinCountry,
                profile.KinCity,
                profile.Picture,
                profile.PictureContentType,
                Status = status,
                WorkflowCode = workflowCode ?? request.WorkflowCode,
                PreparedBy = currentUser.UserId
            });
    }

    private async Task InsertEducationTempAsync(ResourceOnboardingRequest request, CurrentUserContext currentUser)
    {
        const string sql = """
            INSERT INTO tempeducation
            (
                reqno,
                resourceid,
                educationlevelcode,
                educationlevelname,
                major,
                institution,
                datefrom,
                dateto,
                docname,
                doccontenttype,
                doccontent,
                status,
                preparedby,
                requestdate
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @EducationLevelCode,
                @EducationLevelName,
                @Major,
                @Institution,
                @DateFrom,
                @DateTo,
                @DocumentName,
                @DocumentContentType,
                @DocumentContent,
                'New',
                @PreparedBy,
                UTC_TIMESTAMP()
            );
            """;

        foreach (var row in request.EducationRecords)
        {
            await _db.ExecuteAsync(
                sql,
                new
                {
                    request.RequestNo,
                    request.Profile.ResourceId,
                    row.EducationLevelCode,
                    row.EducationLevelName,
                    row.Major,
                    row.Institution,
                    row.DateFrom,
                    row.DateTo,
                    row.DocumentName,
                    row.DocumentContentType,
                    row.DocumentContent,
                    PreparedBy = currentUser.UserId
                });
        }
    }

    private async Task InsertBenevolenceTempAsync(ResourceOnboardingRequest request, CurrentUserContext currentUser)
    {
        const string sql = """
            INSERT INTO tempbenevolence
            (
                reqno,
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
                doccontent,
                status,
                preparedby,
                requestdate
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @Type,
                @FullName,
                @Gender,
                @Relationship,
                @DateOfBirth,
                @Telephone1,
                @Telephone2,
                @StatusValue,
                @Nationality,
                @PhysicalAddress,
                @DocumentName,
                @DocumentContentType,
                @DocumentContent,
                'New',
                @PreparedBy,
                UTC_TIMESTAMP()
            );
            """;

        foreach (var row in request.BenevolenceRecords)
        {
            await _db.ExecuteAsync(
                sql,
                new
                {
                    request.RequestNo,
                    request.Profile.ResourceId,
                    row.Type,
                    row.FullName,
                    row.Gender,
                    row.Relationship,
                    row.DateOfBirth,
                    row.Telephone1,
                    row.Telephone2,
                    StatusValue = row.Status,
                    row.Nationality,
                    row.PhysicalAddress,
                    row.DocumentName,
                    row.DocumentContentType,
                    row.DocumentContent,
                    PreparedBy = currentUser.UserId
                });
        }
    }

    private async Task InsertStatutoryTempAsync(ResourceOnboardingRequest request, CurrentUserContext currentUser)
    {
        const string sql = """
            INSERT INTO tempstatutory
            (
                reqno,
                resourceid,
                statutorycode,
                statutoryname,
                referencenumber,
                docname,
                doccontenttype,
                doccontent,
                status,
                preparedby,
                requestdate
            )
            VALUES
            (
                @RequestNo,
                @ResourceId,
                @StatutoryCode,
                @StatutoryName,
                @ReferenceNumber,
                @DocumentName,
                @DocumentContentType,
                @DocumentContent,
                'New',
                @PreparedBy,
                UTC_TIMESTAMP()
            );
            """;

        foreach (var row in request.StatutoryRecords)
        {
            await _db.ExecuteAsync(
                sql,
                new
                {
                    request.RequestNo,
                    request.Profile.ResourceId,
                    row.StatutoryCode,
                    row.StatutoryName,
                    row.ReferenceNumber,
                    row.DocumentName,
                    row.DocumentContentType,
                    row.DocumentContent,
                    PreparedBy = currentUser.UserId
                });
        }
    }
    private async Task RunSubmitStageAsync(
    string stage,
    string requestNo,
    int resourceId,
    string? workflowCode,
    Func<Task> action)
    {
        try
        {
            _logger.LogInformation(
                "ONBOARDING SUBMIT STAGE STARTED: {Stage}. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                stage,
                requestNo,
                resourceId,
                workflowCode);

            await action();

            _logger.LogInformation(
                "ONBOARDING SUBMIT STAGE COMPLETED: {Stage}. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                stage,
                requestNo,
                resourceId,
                workflowCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "ONBOARDING SUBMIT STAGE FAILED: {Stage}. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                stage,
                requestNo,
                resourceId,
                workflowCode);

            throw;
        }
    }
    private async Task InsertWorkflowTrailAsync(
        string requestNo,
        int resourceId,
        string workflowCode,
        string appCode,
        string action,
        int level,
        string roleName,
        string rolecode,
        string? comment)
    {
        const string sql = """
            INSERT INTO workflowtrail
            (
                reqno,
                resourceid,
                workflowCode,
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
                @rolecode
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
                Comment = NormalizeOptional(comment),
                Level = level,
                RoleName = roleName,
                rolecode = rolecode
            });
    }

    private async Task MarkResourceProgressAsync(int resourceId, string progressStatus)
    {
        const string sql = """
        UPDATE resources
        SET progressstatus = @ProgressStatus
        WHERE resourceid = @ResourceId;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                ResourceId = resourceId,
                ProgressStatus = progressStatus
            });
    }
    private async Task<CurrentUserContext> GetAuthenticatedUserAsync()
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync();

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        if (!currentUser.HasDatabase)
            throw new InvalidOperationException("The current user's database context is missing.");

        return currentUser;
    }

    private static void NormalizeAndValidateRequest(ResourceOnboardingRequest request, CurrentUserContext currentUser)
    {
        if (request.Profile.ResourceId is null or <= 0)
            throw new InvalidOperationException("Resource ID is required.");

        if (request.Profile.ResourceId.Value.ToString() != currentUser.UserId)
            throw new UnauthorizedAccessException("You cannot submit onboarding for another resource.");

        request.Profile.ResourceName = NormalizeRequired(request.Profile.ResourceName, nameof(request.Profile.ResourceName));
        request.Profile.ContactEmail = NormalizeRequired(request.Profile.ContactEmail, nameof(request.Profile.ContactEmail));
        request.Profile.PhoneNo = NormalizeRequired(request.Profile.PhoneNo, nameof(request.Profile.PhoneNo));

        request.Profile.Email = request.Profile.ContactEmail;
        request.Profile.Tel = request.Profile.PhoneNo;
        request.Profile.UserId = currentUser.UserId;
        request.Profile.DatabaseCode = currentUser.DatabaseCode;
        request.Profile.CompanyCode = currentUser.CompanyCode;
        request.Profile.AppCode = currentUser.AppCode;
    }
    public async Task<ResourceProfileView?> GetCurrentResourceProfileAsync()
    {
        var profile = await GetCurrentUserProfileAsync();

        if (profile is null || profile.ResourceId is null or <= 0)
            return null;
        var currentUser = await _currentUserService.GetCurrentUserAsync();

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");
        var resourceId = profile.ResourceId.Value;

        var latestTemp = await LoadLatestProfileSnapshotAsync(resourceId);

        var finalProfile = latestTemp ?? profile;

        finalProfile.UserId = profile.UserId;
        finalProfile.CompanyCode = profile.CompanyCode;
        finalProfile.DatabaseCode = profile.DatabaseCode;
        finalProfile.AppCode = profile.AppCode;

        var requestNo = await GetLatestProfileRequestNoAsync(resourceId);

        var education = new List<ResourceEducationRequest>();
        var benevolence = new List<ResourceBenevolenceRequest>();
        var statutory = new List<ResourceStatutoryRequest>();

        if (!string.IsNullOrWhiteSpace(requestNo))
        {
            education.AddRange((await LoadTempEducationAsync(requestNo, resourceId)).Select(ToEducationRequest));
            benevolence.AddRange((await LoadTempBenevolenceAsync(requestNo, resourceId)).Select(ToBenevolenceRequest));
            statutory.AddRange((await LoadTempStatutoryAsync(requestNo, resourceId)).Select(ToStatutoryRequest));
        }

        var hasPendingApproval = await HasPendingApprovalAsync(resourceId);

        var view = new ResourceProfileView
        {
            Profile = finalProfile,
            EducationRecords = education,
            BenevolenceRecords = benevolence,
            StatutoryRecords = statutory,
            HasPendingApproval = hasPendingApproval
        };

        view.Documents.AddRange(BuildProfileDocuments(education, benevolence, statutory));
        var workflowInfo = await LoadWorkflowSidebarInfoAsync(resourceId, currentUser);

        if (workflowInfo is not null)
        {
            view.WorkflowCode = workflowInfo.WorkflowCode;
            view.WorkflowDescription = workflowInfo.WorkflowDescription;
            view.FinalApprovalRoleCode = workflowInfo.FinalApprovalRoleCode;
            view.FinalApprovalRoleDescription = workflowInfo.FinalApprovalRoleDescription;
            view.FinalApproverUserId = workflowInfo.FinalApproverUserId;
            view.FinalApproverName = workflowInfo.FinalApproverName;
            view.FinalApproverPicture = workflowInfo.FinalApproverPicture;
            view.FinalApproverPictureContentType = workflowInfo.FinalApproverPictureContentType;
        }
        return view;
    }

    private async Task<string?> GetLatestProfileRequestNoAsync(int resourceId)
    {
        const string sql = """
        SELECT reqno
        FROM tempsresource
        WHERE resourceid = @ResourceId
        ORDER BY requestdate DESC, autonumber DESC
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { ResourceId = resourceId });
    }

    private async Task<ResourceOnboardingProfile?> LoadLatestProfileSnapshotAsync(int resourceId)
    {
        const string sql = """
        SELECT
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
            status AS Progress,
            workflowcode AS WorkflowCode
        FROM tempsresource
        WHERE resourceid = @ResourceId
        ORDER BY requestdate DESC, autonumber DESC
        LIMIT 1;
        """;

        var profile = await _db.QueryFirstOrDefaultAsync<ResourceOnboardingProfile>(
            sql,
            new { ResourceId = resourceId });

        if (profile is null)
            return null;

        profile.Email = profile.ContactEmail;
        profile.Tel = profile.PhoneNo;

        return profile;
    }

    private static ResourceEducationRequest ToEducationRequest(ResourceEducationRecord row)
    {
        return new ResourceEducationRequest
        {
            EducationLevelCode = row.EducationLevelCode,
            EducationLevelName = row.EducationLevelName,
            Major = row.Major,
            Institution = row.Institution,
            DateFrom = row.DateFrom,
            DateTo = row.DateTo,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static ResourceBenevolenceRequest ToBenevolenceRequest(ResourceBenevolenceRecord row)
    {
        return new ResourceBenevolenceRequest
        {
            Type = row.Type,
            FullName = row.FullName,
            Gender = row.Gender,
            Relationship = row.Relationship,
            DateOfBirth = row.DateOfBirth,
            Telephone1 = row.Telephone1,
            Telephone2 = row.Telephone2,
            Status = row.Status,
            Nationality = row.Nationality,
            PhysicalAddress = row.PhysicalAddress,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static ResourceStatutoryRequest ToStatutoryRequest(ResourceStatutoryRecord row)
    {
        return new ResourceStatutoryRequest
        {
            StatutoryCode = row.StatutoryCode,
            StatutoryName = row.StatutoryName,
            ReferenceNumber = row.ReferenceNumber,
            DocumentName = row.DocumentName,
            DocumentContentType = row.DocumentContentType,
            DocumentContent = row.DocumentContent
        };
    }

    private static List<ResourceProfileDocumentView> BuildProfileDocuments(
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
    private static int GetRequiredResourceId(ResourceOnboardingRequest request)
    {
        if (request.Profile.ResourceId is null or <= 0)
            throw new InvalidOperationException("Resource ID is required.");

        return request.Profile.ResourceId.Value;
    }

    private static ResourceOnboardingStatus ResolveStatus(string? progress)
    {
        return progress?.Trim().ToLowerInvariant() switch
        {
            "completed" => ResourceOnboardingStatus.Approved,
            "approved" => ResourceOnboardingStatus.Approved,
            "submitted" => ResourceOnboardingStatus.Submitted,
            "rejected" => ResourceOnboardingStatus.Rejected,
            _ => ResourceOnboardingStatus.Draft
        };
    }

    private static string NormalizeRequired(string value, string parameterName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{parameterName} is required.");

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }
    private async Task<ResourceWorkflowSidebarInfo?> LoadWorkflowSidebarInfoAsync(
    int resourceId,
    CurrentUserContext currentUser)
    {
        const string workflowCodeSql = """
        SELECT workflowcode
        FROM tempsresource
        WHERE resourceid = @ResourceId
          AND workflowcode IS NOT NULL
          AND workflowcode <> ''
        ORDER BY requestdate DESC, autonumber DESC
        LIMIT 1;
        """;

        var workflowCode = await _db.QueryFirstOrDefaultAsync<string>(
            workflowCodeSql,
            new { ResourceId = resourceId });

        if (string.IsNullOrWhiteSpace(workflowCode))
            return null;

        const string workflowSql = """
        SELECT
            workflowcode AS WorkflowCode,
            workflowdsc AS WorkflowDescription,
            level1role AS Level1Role,
            level2role AS Level2Role,
            level3role AS Level3Role,
            level4role AS Level4Role,
            level5role AS Level5Role
        FROM workflow
        WHERE workflowcode = @WorkflowCode
          AND (
                databasecode = @DatabaseCode
                OR databasecode IS NULL
                OR databasecode = ''
              )
        ORDER BY
            CASE WHEN databasecode = @DatabaseCode THEN 0 ELSE 1 END,
            autonumber DESC
        LIMIT 1;
        """;

        var workflow = await _db.QueryFirstOrDefaultAsync<dynamic>(
            workflowSql,
            new
            {
                WorkflowCode = workflowCode.Trim(),
                DatabaseCode = currentUser.DatabaseCode
            });

        if (workflow is null)
            return null;

        string finalRoleCode =
            FirstNotEmptyFromLast(
                workflow.Level5Role?.ToString(),
                workflow.Level4Role?.ToString(),
                workflow.Level3Role?.ToString(),
                workflow.Level2Role?.ToString(),
                workflow.Level1Role?.ToString());

        if (string.IsNullOrWhiteSpace(finalRoleCode))
            return null;

        const string roleSql = """
        SELECT roledsc
        FROM workflowroles
        WHERE rolecode = @RoleCode
        LIMIT 1;
        """;

        var roleDescription = await _db.QueryFirstOrDefaultAsync<string>(
            roleSql,
            new { RoleCode = finalRoleCode });

        const string approverSql = """
        SELECT
            userid AS FinalApproverUserId,
            fullname AS FinalApproverName,
            picture AS FinalApproverPicture,
            picturecontenttype AS FinalApproverPictureContentType
        FROM users
        WHERE workflowrolecode = @RoleCode
          AND appcode = @AppCode
          AND databasecode = @DatabaseCode
        ORDER BY userid
        LIMIT 1;
        """;

        var approver = await _db.QueryFirstOrDefaultAsync<ResourceWorkflowSidebarInfo>(
            approverSql,
            new
            {
                RoleCode = finalRoleCode,
                currentUser.AppCode,
                currentUser.DatabaseCode
            });

        return new ResourceWorkflowSidebarInfo
        {
            WorkflowCode = workflowCode.Trim(),
            WorkflowDescription = workflow.WorkflowDescription?.ToString() ?? string.Empty,
            FinalApprovalRoleCode = finalRoleCode,
            FinalApprovalRoleDescription = roleDescription ?? finalRoleCode,

            FinalApproverUserId = approver?.FinalApproverUserId ?? string.Empty,
            FinalApproverName = approver?.FinalApproverName ?? string.Empty,
            FinalApproverPicture = approver?.FinalApproverPicture,
            FinalApproverPictureContentType = approver?.FinalApproverPictureContentType
        };
    }

    private static string FirstNotEmptyFromLast(params string?[] values)
    {
        foreach (var value in values)
        {
            if (!string.IsNullOrWhiteSpace(value))
                return value.Trim();
        }

        return string.Empty;
    }
    private async Task NotifySafelyAsync(string stage,string requestNo,int resourceId,string workflowCode,Func<Task> notificationAction)
    {
        try
        {
            await notificationAction();

            _logger.LogInformation(
                "ONBOARDING NOTIFICATION COMPLETED: {Stage}. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                stage,
                requestNo,
                resourceId,
                workflowCode);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "ONBOARDING NOTIFICATION FAILED: {Stage}. RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                stage,
                requestNo,
                resourceId,
                workflowCode);
        }
    }

}