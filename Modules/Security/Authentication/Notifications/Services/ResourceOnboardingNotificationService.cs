using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Database.Interface;
using System.Net;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class ResourceOnboardingNotificationService : IResourceOnboardingNotificationService
{
    private readonly IDapperExecutor _db;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<ResourceOnboardingNotificationService> _logger;

    public ResourceOnboardingNotificationService(
        IDapperExecutor db,
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<ResourceOnboardingNotificationService> logger)
    {
        _db = db;
        _emailSender = emailSender;
        _smsSender = smsSender;
        _logger = logger;
    }

    public async Task NotifyApproverAsync(string roleCode,string requestNo,int resourceId,string workflowCode,CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(roleCode))
                return;

            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);
            if (request is null)
                return;

            var approvers = await GetApproversByRoleAsync(roleCode, request.AppCode, request.DatabaseCode, cancellationToken);

            foreach (var approver in approvers)
            {
                var subject = "Resource Onboarding Approval Required";

                var plainText =
                    $"Hello {approver.FullName}, resource onboarding request {requestNo} for {request.ResourceName} requires your approval.";

                var html = BuildEmailHtml(
                    "Resource Onboarding Approval Required",
                    approver.FullName,
                    $"""
                    <p>A resource onboarding request requires your approval.</p>
                    <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                    <p><strong>Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                    <p><strong>Workflow:</strong> {WebUtility.HtmlEncode(workflowCode)}</p>
                    """);

                await SendEmailAndSmsSafeAsync(
                    approver.Email,
                    approver.FullName,
                    approver.Tel,
                    subject,
                    plainText,
                    html,
                    $"SmartHouse approval required: Request {requestNo} for {request.ResourceName}.",
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to notify approver. RoleCode: {RoleCode}, RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                roleCode, requestNo, resourceId);
        }
    }

    public async Task NotifyRequesterApprovedAsync(string requestNo,int resourceId,CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);
            if (request is null)
                return;

            await SendEmailAndSmsSafeAsync(
                request.Email,
                request.ResourceName,
                request.Tel,
                "Resource Onboarding Approved",
                $"Hello {request.ResourceName}, your onboarding request {requestNo} has been fully approved.",
                BuildEmailHtml(
                    "Resource Onboarding Approved",
                    request.ResourceName,
                    $"""
                    <p>Your resource onboarding request has been fully approved.</p>
                    <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                    """),
                $"SmartHouse: Your onboarding request {requestNo} has been approved.",
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to notify requester approval. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo, resourceId);
        }
    }

    public async Task NotifyRequesterRejectedAsync(string requestNo,int resourceId,string? remarks,CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);
            if (request is null)
                return;

            await SendEmailAndSmsSafeAsync(
                request.Email,
                request.ResourceName,
                request.Tel,
                "Resource Onboarding Rejected",
                $"Hello {request.ResourceName}, your onboarding request {requestNo} was rejected. Remarks: {remarks}",
                BuildEmailHtml(
                    "Resource Onboarding Rejected",
                    request.ResourceName,
                    $"""
                    <p>Your resource onboarding request was rejected.</p>
                    <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                    <p><strong>Remarks:</strong> {WebUtility.HtmlEncode(remarks ?? "-")}</p>
                    """),
                $"SmartHouse: Your onboarding request {requestNo} was rejected.",
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex,
                "Failed to notify requester rejection. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo, resourceId);
        }
    }

    private async Task<ResourceRequestNotificationInfo?> GetRequestAsync(string requestNo,int resourceId,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                tr.reqno AS RequestNo,
                tr.resourceid AS ResourceId,
                COALESCE(NULLIF(TRIM(tr.resourcename), ''), CONCAT('Resource ', tr.resourceid)) AS ResourceName,
                tr.contactemail AS Email,
                tr.phoneno AS Tel,
                tr.workflowcode AS WorkflowCode,
                u.appcode AS AppCode,
                u.databasecode AS DatabaseCode
            FROM tempsresource tr
            LEFT JOIN users u
                ON u.userid = tr.preparedby
            WHERE tr.reqno = @RequestNo
              AND tr.resourceid = @ResourceId
            ORDER BY tr.requestdate DESC
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceRequestNotificationInfo>(
            sql,
            new { RequestNo = requestNo, ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }

    private async Task<IReadOnlyList<ApproverNotificationInfo>> GetApproversByRoleAsync(string roleCode,string? appCode,string? databaseCode,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                userid AS UserId,
                COALESCE(NULLIF(TRIM(fullname), ''), userid) AS FullName,
                email AS Email,
                tel AS Tel
            FROM users
            WHERE workflowrolecode = @RoleCode
              AND isactive = 1
              AND (@AppCode IS NULL OR @AppCode = '' OR appcode = @AppCode)
              AND (@DatabaseCode IS NULL OR @DatabaseCode = '' OR databasecode = @DatabaseCode)
            ORDER BY userid;
            """;

        var rows = await _db.QueryAsync<ApproverNotificationInfo>(
            sql,
            new
            {
                RoleCode = roleCode.Trim(),
                AppCode = appCode?.Trim(),
                DatabaseCode = databaseCode?.Trim()
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task SendEmailAndSmsSafeAsync(string? email,string? name,string? tel,string subject,string plainText,string html,string sms,CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(email))
        {
            var emailResult = await _emailSender.SendAsync(
                new EmailMessage
                {
                    ToEmail = email.Trim(),
                    ToName = name?.Trim() ?? string.Empty,
                    Subject = subject,
                    PlainTextBody = plainText,
                    HtmlBody = html
                },
                cancellationToken);

            if (!emailResult.Succeeded)
                _logger.LogWarning("Resource onboarding email failed. Email: {Email}, Error: {Error}", email, emailResult.Message);
        }

        if (!string.IsNullOrWhiteSpace(tel))
        {
            var smsResult = await _smsSender.SendAsync(
                new SmsMessage
                {
                    PhoneNumber = tel.Trim(),
                    Message = sms
                },
                cancellationToken);

            if (!smsResult.Succeeded)
                _logger.LogWarning("Resource onboarding SMS failed. Tel: {Tel}, Error: {Error}", tel, smsResult.Message);
        }
    }

    private static string BuildEmailHtml(string title, string name, string body)
    {
        return $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#f4f7fb;padding:24px;">
            <div style="max-width:620px;margin:0 auto;background:#ffffff;border-radius:10px;padding:28px;border:1px solid #e5e7eb;">
                <h2 style="margin-top:0;color:#111827;">{WebUtility.HtmlEncode(title)}</h2>
                <p>Hello <strong>{WebUtility.HtmlEncode(name)}</strong>,</p>
                {body}
                <p style="font-size:13px;color:#64748b;margin-top:24px;">
                    This is an automated SmartHouse notification.
                </p>
            </div>
        </div>
        """;
    }

    private sealed class ResourceRequestNotificationInfo
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Tel { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;
        public string AppCode { get; set; } = string.Empty;
        public string DatabaseCode { get; set; } = string.Empty;
    }

    private sealed class ApproverNotificationInfo
    {
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Tel { get; set; } = string.Empty;
    }
}