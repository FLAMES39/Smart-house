using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using System.Net;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public sealed class ResourceLifecycleNotificationService : IResourceLifecycleNotificationService
{
    private readonly IDapperExecutor _db;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<ResourceLifecycleNotificationService> _logger;

    public ResourceLifecycleNotificationService(
        IDapperExecutor db,
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<ResourceLifecycleNotificationService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
        _smsSender = smsSender ?? throw new ArgumentNullException(nameof(smsSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task NotifyTransferApproverAsync(
        string roleCode,
        string requestNo,
        int resourceId,
        string workflowCode,
        CancellationToken cancellationToken = default)
    {
        await NotifyApproverAsync(
            roleCode,
            requestNo,
            resourceId,
            workflowCode,
            requestTable: "resourcetransferrequests",
            title: "Resource Transfer Approval Required",
            subject: "Resource Transfer Approval Required",
            actionText: "A resource transfer request requires your approval.",
            cancellationToken);
    }

    public async Task NotifyOffboardingApproverAsync(
        string roleCode,
        string requestNo,
        int resourceId,
        string workflowCode,
        CancellationToken cancellationToken = default)
    {
        await NotifyApproverAsync(
            roleCode,
            requestNo,
            resourceId,
            workflowCode,
            requestTable: "resourceoffboardingrequests",
            title: "Resource Offboarding Approval Required",
            subject: "Resource Offboarding Approval Required",
            actionText: "A resource offboarding request requires your approval.",
            cancellationToken);
    }

    public async Task NotifyTransferRequesterApprovedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "resourcetransferrequests",
            "Resource Transfer Approved",
            "Your resource transfer request has been approved.",
            "SmartHouse: Your resource transfer request has been approved.",
            cancellationToken);
    }

    public async Task NotifyTransferRequesterRejectedAsync(
        string requestNo,
        int resourceId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "resourcetransferrequests",
            "Resource Transfer Rejected",
            $"Your resource transfer request has been rejected. Reason: {reason}",
            $"SmartHouse: Your resource transfer request was rejected. {reason}",
            cancellationToken);
    }

    public async Task NotifyOffboardingRequesterApprovedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "resourceoffboardingrequests",
            "Resource Offboarding Approved",
            "Your resource offboarding request has been approved.",
            "SmartHouse: Your resource offboarding request has been approved.",
            cancellationToken);
    }

    public async Task NotifyOffboardingRequesterRejectedAsync(
        string requestNo,
        int resourceId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "resourceoffboardingrequests",
            "Resource Offboarding Rejected",
            $"Your resource offboarding request has been rejected. Reason: {reason}",
            $"SmartHouse: Your resource offboarding request was rejected. {reason}",
            cancellationToken);
    }

    private async Task NotifyApproverAsync(
        string roleCode,
        string requestNo,
        int resourceId,
        string workflowCode,
        string requestTable,
        string title,
        string subject,
        string actionText,
        CancellationToken cancellationToken)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(roleCode))
                return;

            var request = await GetRequestAsync(requestTable, requestNo, resourceId, cancellationToken);

            if (request is null)
                return;

            var approvers = await GetApproversByRoleAsync(
                roleCode,
                request.AppCode,
                request.DatabaseCode,
                cancellationToken);

            foreach (var approver in approvers)
            {
                var plainText =
                    $"Hello {approver.FullName}, {actionText} Request {requestNo} for {request.ResourceName} requires your approval.";

                var html = BuildEmailHtml(
                    title,
                    approver.FullName,
                    $"""
                    <p>{WebUtility.HtmlEncode(actionText)}</p>
                    <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                    <p><strong>Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                    <p><strong>Requested By:</strong> {WebUtility.HtmlEncode(request.RequestedByName)}</p>
                    <p><strong>Workflow:</strong> {WebUtility.HtmlEncode(workflowCode)}</p>
                    """);

                var sms =
                    $"SmartHouse approval required: {requestNo} for {request.ResourceName}.";

                await SendEmailAndSmsSafeAsync(
                    approver.Email,
                    approver.FullName,
                    approver.Tel,
                    subject,
                    plainText,
                    html,
                    sms,
                    cancellationToken);
            }
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify lifecycle approver. Table: {Table}, RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestTable,
                requestNo,
                resourceId);
        }
    }

    private async Task NotifyRequesterAsync(
        string requestNo,
        int resourceId,
        string requestTable,
        string subject,
        string message,
        string sms,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = await GetRequestAsync(requestTable, requestNo, resourceId, cancellationToken);

            if (request is null)
                return;

            var html = BuildEmailHtml(
                subject,
                request.RequestedByName,
                $"""
                <p>{WebUtility.HtmlEncode(message)}</p>
                <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                <p><strong>Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                """);

            await SendEmailAndSmsSafeAsync(
                request.RequestedByEmail,
                request.RequestedByName,
                request.RequestedByTel,
                subject,
                $"Hello {request.RequestedByName}, {message}",
                html,
                sms,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify lifecycle requester. Table: {Table}, RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestTable,
                requestNo,
                resourceId);
        }
    }

    private async Task<ResourceLifecycleNotificationInfo?> GetRequestAsync(
        string requestTable,
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        var sql = $"""
            SELECT
                lr.requestno AS RequestNo,
                lr.resourceid AS ResourceId,
                COALESCE(lr.resourcename, r.resourcename, CONCAT('Resource ', lr.resourceid)) AS ResourceName,
                COALESCE(lr.workflowcode, '') AS WorkflowCode,
                COALESCE(lr.requestedbyuserid, '') AS RequestedByUserId,
                COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, lr.requestedbyuserid) AS RequestedByName,
                COALESCE(u.email, '') AS RequestedByEmail,
                COALESCE(u.tel, '') AS RequestedByTel,
                COALESCE(u.appcode, '') AS AppCode,
                COALESCE(u.databasecode, '') AS DatabaseCode
            FROM {requestTable} lr
            LEFT JOIN users u
                ON u.userid = lr.requestedbyuserid
            LEFT JOIN resources r
                ON r.resourceid = lr.resourceid
            WHERE lr.requestno = @RequestNo
              AND lr.resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceLifecycleNotificationInfo?>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task<IReadOnlyList<ApproverNotificationInfo>> GetApproversByRoleAsync(
        string roleCode,
        string? appCode,
        string? databaseCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                userid AS UserId,
                COALESCE(NULLIF(TRIM(fullname), ''), username, userid) AS FullName,
                COALESCE(email, '') AS Email,
                COALESCE(tel, '') AS Tel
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

    private async Task SendEmailAndSmsSafeAsync(
        string? email,
        string? name,
        string? tel,
        string subject,
        string plainText,
        string html,
        string sms,
        CancellationToken cancellationToken)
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
            {
                _logger.LogWarning(
                    "Resource lifecycle email failed. Email: {Email}, Error: {Error}",
                    email,
                    emailResult.Message);
            }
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
            {
                _logger.LogWarning(
                    "Resource lifecycle SMS failed. Tel: {Tel}, Error: {Error}",
                    tel,
                    smsResult.Message);
            }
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


    private sealed class ResourceLifecycleNotificationInfo
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;

        public string RequestedByUserId { get; set; } = string.Empty;
        public string RequestedByName { get; set; } = string.Empty;
        public string RequestedByEmail { get; set; } = string.Empty;
        public string RequestedByTel { get; set; } = string.Empty;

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