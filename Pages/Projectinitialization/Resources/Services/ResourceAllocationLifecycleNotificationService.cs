using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using System.Net;


namespace SmartHouse.Pages.Projectinitialization.ResourceAllocation.Services;

public sealed class ResourceAllocationLifecycleNotificationService: IResourceAllocationLifecycleNotificationService
{
    private readonly IDapperExecutor _db;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<ResourceAllocationLifecycleNotificationService> _logger;

    public ResourceAllocationLifecycleNotificationService(
        IDapperExecutor db,
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<ResourceAllocationLifecycleNotificationService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
        _smsSender = smsSender ?? throw new ArgumentNullException(nameof(smsSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task NotifyApproverAsync(
        string roleCode,
        string requestNo,
        int resourceId,
        string workflowCode,
        CancellationToken cancellationToken = default)
    {
        try
        {
            if (string.IsNullOrWhiteSpace(roleCode))
                return;

            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
                return;

            var approvers = await GetApproversByRoleAsync(
                roleCode,
                request.AppCode,
                request.DatabaseCode,
                cancellationToken);

            foreach (var approver in approvers)
            {
                var subject = "Resource Allocation Approval Required";

                var plainText =
                    $"Hello {approver.FullName}, allocation request {requestNo} for task {request.TaskName} requires your approval.";

                var html = BuildEmailHtml(
                    subject,
                    approver.FullName,
                    $"""
                    <p>A resource allocation lifecycle request requires your approval.</p>
                    <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                    <p><strong>Type:</strong> {WebUtility.HtmlEncode(request.RequestType)}</p>
                    <p><strong>Task:</strong> {WebUtility.HtmlEncode(request.TaskName)}</p>
                    <p><strong>Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                    <p><strong>Replacement:</strong> {WebUtility.HtmlEncode(request.NewResourceName)}</p>
                    <p><strong>Workflow:</strong> {WebUtility.HtmlEncode(workflowCode)}</p>
                    """);

                var sms =
                    $"SmartHouse approval required: allocation request {requestNo} for task {request.TaskName}.";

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
                "Failed to notify allocation lifecycle approvers. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
    }

    public async Task NotifyRequesterApprovedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "Resource Allocation Request Approved",
            "Your resource allocation lifecycle request has been approved.",
            "SmartHouse: Your resource allocation request has been approved.",
            cancellationToken);
    }

    public async Task NotifyRequesterRejectedAsync(
        string requestNo,
        int resourceId,
        string reason,
        CancellationToken cancellationToken = default)
    {
        await NotifyRequesterAsync(
            requestNo,
            resourceId,
            "Resource Allocation Request Rejected",
            $"Your resource allocation lifecycle request has been rejected. Reason: {reason}",
            $"SmartHouse: Your resource allocation request was rejected. {reason}",
            cancellationToken);
    }

    public async Task NotifyOldResourceClosedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
                return;

            var oldResourceUser = await GetResourceUserAsync(resourceId, cancellationToken);

            if (oldResourceUser is null)
                return;

            var subject = "Allocation Responsibility Updated";

            var plainText =
                $"Hello {oldResourceUser.FullName}, your allocation on task {request.TaskName} has been updated.";

            var html = BuildEmailHtml(
                subject,
                oldResourceUser.FullName,
                $"""
                <p>Your allocation responsibility has been updated.</p>
                <p><strong>Task:</strong> {WebUtility.HtmlEncode(request.TaskName)}</p>
                <p><strong>Action:</strong> {WebUtility.HtmlEncode(request.RequestType)}</p>
                <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                """);

            var sms =
                $"SmartHouse: Your allocation on task {request.TaskName} has been updated.";

            await SendEmailAndSmsSafeAsync(
                oldResourceUser.Email,
                oldResourceUser.FullName,
                oldResourceUser.Tel,
                subject,
                plainText,
                html,
                sms,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify old resource about allocation closure. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
    }

    public async Task NotifyNewResourceAssignedAsync(
        string requestNo,
        int newResourceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestByNewResourceAsync(requestNo, newResourceId, cancellationToken);

            if (request is null)
                return;

            var newResourceUser = await GetResourceUserAsync(newResourceId, cancellationToken);

            if (newResourceUser is null)
                return;

            var subject = "New Task Allocation Assigned";

            var plainText =
                $"Hello {newResourceUser.FullName}, you have been assigned to task {request.TaskName}.";

            var html = BuildEmailHtml(
                subject,
                newResourceUser.FullName,
                $"""
                <p>You have been assigned to a task through allocation reassignment/handover.</p>
                <p><strong>Task:</strong> {WebUtility.HtmlEncode(request.TaskName)}</p>
                <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                <p><strong>Previous Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                """);

            var sms =
                $"SmartHouse: You have been assigned to task {request.TaskName}.";

            await SendEmailAndSmsSafeAsync(
                newResourceUser.Email,
                newResourceUser.FullName,
                newResourceUser.Tel,
                subject,
                plainText,
                html,
                sms,
                cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify new resource about allocation assignment. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                newResourceId);
        }
    }

    private async Task NotifyRequesterAsync(
        string requestNo,
        int resourceId,
        string subject,
        string message,
        string sms,
        CancellationToken cancellationToken)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
                return;

            var html = BuildEmailHtml(
                subject,
                request.RequestedByName,
                $"""
                <p>{WebUtility.HtmlEncode(message)}</p>
                <p><strong>Request No:</strong> {WebUtility.HtmlEncode(requestNo)}</p>
                <p><strong>Task:</strong> {WebUtility.HtmlEncode(request.TaskName)}</p>
                <p><strong>Resource:</strong> {WebUtility.HtmlEncode(request.ResourceName)}</p>
                <p><strong>Replacement:</strong> {WebUtility.HtmlEncode(request.NewResourceName)}</p>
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
                "Failed to notify allocation lifecycle requester. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
    }

    private async Task<AllocationNotificationInfo?> GetRequestAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                ar.requestno AS RequestNo,
                ar.requesttype AS RequestType,
                ar.projectcode AS ProjectCode,
                ar.taskid AS TaskId,
                COALESCE(ar.taskname, '') AS TaskName,
                ar.resourceid AS ResourceId,
                COALESCE(ar.resourcename, '') AS ResourceName,
                ar.newresourceid AS NewResourceId,
                COALESCE(ar.newresourcename, '') AS NewResourceName,
                COALESCE(ar.requestedbyuserid, '') AS RequestedByUserId,
                COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, ar.requestedbyuserid) AS RequestedByName,
                COALESCE(u.email, '') AS RequestedByEmail,
                COALESCE(u.tel, '') AS RequestedByTel,
                COALESCE(u.appcode, '') AS AppCode,
                COALESCE(u.databasecode, '') AS DatabaseCode
            FROM resourceallocationrequests ar
            LEFT JOIN users u
                ON u.userid = ar.requestedbyuserid
            WHERE ar.requestno = @RequestNo
              AND ar.resourceid = @ResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<AllocationNotificationInfo?>(
            sql,
            new
            {
                RequestNo = requestNo,
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task<AllocationNotificationInfo?> GetRequestByNewResourceAsync(
        string requestNo,
        int newResourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                ar.requestno AS RequestNo,
                ar.requesttype AS RequestType,
                ar.projectcode AS ProjectCode,
                ar.taskid AS TaskId,
                COALESCE(ar.taskname, '') AS TaskName,
                ar.resourceid AS ResourceId,
                COALESCE(ar.resourcename, '') AS ResourceName,
                ar.newresourceid AS NewResourceId,
                COALESCE(ar.newresourcename, '') AS NewResourceName,
                COALESCE(ar.requestedbyuserid, '') AS RequestedByUserId,
                COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, ar.requestedbyuserid) AS RequestedByName,
                COALESCE(u.email, '') AS RequestedByEmail,
                COALESCE(u.tel, '') AS RequestedByTel,
                COALESCE(u.appcode, '') AS AppCode,
                COALESCE(u.databasecode, '') AS DatabaseCode
            FROM resourceallocationrequests ar
            LEFT JOIN users u
                ON u.userid = ar.requestedbyuserid
            WHERE ar.requestno = @RequestNo
              AND ar.newresourceid = @NewResourceId
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<AllocationNotificationInfo?>(
            sql,
            new
            {
                RequestNo = requestNo,
                NewResourceId = newResourceId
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

    private async Task<ResourceUserNotificationInfo?> GetResourceUserAsync(
        int resourceId,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                u.userid AS UserId,
                COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid) AS FullName,
                COALESCE(u.email, '') AS Email,
                COALESCE(u.tel, '') AS Tel
            FROM users u
            WHERE u.userid REGEXP '^[0-9]+$'
              AND CAST(u.userid AS UNSIGNED) = @ResourceId
              AND u.isactive = 1
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceUserNotificationInfo?>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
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
                    "Allocation lifecycle email failed. Email: {Email}, Error: {Error}",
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
                    "Allocation lifecycle SMS failed. Tel: {Tel}, Error: {Error}",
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
                <p>Hello {WebUtility.HtmlEncode(name)},</p>
                {body}
                <p style="margin-top:24px;color:#6b7280;font-size:13px;">
                    This is an automated SmartHouse notification.
                </p>
            </div>
        </div>
        """;
    }

    private sealed class AllocationNotificationInfo
    {
        public string RequestNo { get; set; } = string.Empty;
        public string RequestType { get; set; } = string.Empty;
        public string ProjectCode { get; set; } = string.Empty;
        public string TaskId { get; set; } = string.Empty;
        public string TaskName { get; set; } = string.Empty;

        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;

        public int? NewResourceId { get; set; }
        public string NewResourceName { get; set; } = string.Empty;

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

    private sealed class ResourceUserNotificationInfo
    {
        public string UserId { get; set; } = string.Empty;
        public string FullName { get; set; } = string.Empty;
        public string Email { get; set; } = string.Empty;
        public string Tel { get; set; } = string.Empty;
    }
}