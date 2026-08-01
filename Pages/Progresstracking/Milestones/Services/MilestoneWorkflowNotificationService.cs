using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Progresstracking.Milestones.Constants;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using System.Net;
using static SmartHouse.Pages.Progresstracking.Milestones.Constants.MilestoneConstants;

namespace SmartHouse.Pages.Progresstracking.Milestones.Services;

public sealed class MilestoneWorkflowNotificationService : IMilestoneWorkflowNotificationService
{
    private readonly IDapperExecutor _db;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<MilestoneWorkflowNotificationService> _logger;

    public MilestoneWorkflowNotificationService(
        IDapperExecutor db,
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<MilestoneWorkflowNotificationService> logger)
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
            {
                _logger.LogWarning(
                    "Milestone approver notification skipped because role code is empty. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                    requestNo,
                    resourceId);

                return;
            }

            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
            {
                _logger.LogWarning(
                    "Milestone approver notification skipped because request was not found. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                    requestNo,
                    resourceId);

                return;
            }

            var approvers = await GetApproversByRoleAsync(
                roleCode,
                request.AppCode,
                request.DatabaseCode,
                cancellationToken);

            if (!approvers.Any())
            {
                _logger.LogWarning(
                    "Milestone approver notification skipped because no active approvers were found. RoleCode: {RoleCode}, RequestNo: {RequestNo}, AppCode: {AppCode}, DatabaseCode: {DatabaseCode}",
                    roleCode,
                    requestNo,
                    request.AppCode,
                    request.DatabaseCode);

                return;
            }

            foreach (var approver in approvers)
            {
                var subject = $"Milestone Approval Required - {request.RequestNo}";

                var plainText =
                    $"Hello {approver.FullName}, milestone request {request.RequestNo} " +
                    $"({request.RequestTypeDisplay}) for {request.MilestoneCode} - {request.MilestoneName} requires your approval.";

                var html = BuildEmailHtml(
                    "Milestone Approval Required",
                    approver.FullName,
                    $"""
                    <p>A milestone workflow request requires your approval.</p>

                    {BuildRequestSummaryHtml(request)}

                    <div style="margin-top:18px;padding:14px;border-left:4px solid #2563eb;background:#eff6ff;border-radius:8px;">
                        <p style="margin:0;color:#1e3a8a;font-size:13px;">
                            Please review this request in SmartHouse under <strong>Approvals &amp; Workflow</strong>.
                        </p>
                    </div>
                    """);

                var sms =
                    $"SmartHouse approval required: {request.RequestTypeDisplay} request {request.RequestNo} " +
                    $"for milestone {request.MilestoneCode}.";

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

            _logger.LogInformation(
                "Milestone approver notification completed. RequestNo: {RequestNo}, RoleCode: {RoleCode}, ApproverCount: {ApproverCount}",
                requestNo,
                roleCode,
                approvers.Count);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify milestone approver. RoleCode: {RoleCode}, RequestNo: {RequestNo}, ResourceId: {ResourceId}, WorkflowCode: {WorkflowCode}",
                roleCode,
                requestNo,
                resourceId,
                workflowCode);
        }
    }

    public async Task NotifyRequesterApprovedAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
            {
                _logger.LogWarning(
                    "Milestone requester approval notification skipped because request was not found. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                    requestNo,
                    resourceId);

                return;
            }

            var subject = $"Milestone Request Approved - {request.RequestNo}";

            var plainText =
                $"Hello {request.RequesterName}, your milestone request {request.RequestNo} " +
                $"({request.RequestTypeDisplay}) for {request.MilestoneCode} - {request.MilestoneName} has been fully approved.";

            var html = BuildEmailHtml(
                "Milestone Request Approved",
                request.RequesterName,
                $"""
                <p>Your milestone workflow request has been fully approved.</p>

                {BuildRequestSummaryHtml(request)}

                <div style="margin-top:18px;padding:14px;border-left:4px solid #059669;background:#ecfdf5;border-radius:8px;">
                    <p style="margin:0;color:#065f46;font-size:13px;">
                        The approved action has now been applied to the milestone records.
                    </p>
                </div>
                """);

            var sms =
                $"SmartHouse: Milestone request {request.RequestNo} has been approved.";

            await SendEmailAndSmsSafeAsync(
                request.RequesterEmail,
                request.RequesterName,
                request.RequesterTel,
                subject,
                plainText,
                html,
                sms,
                cancellationToken);

            _logger.LogInformation(
                "Milestone requester approval notification completed. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify milestone requester approval. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
    }

    public async Task NotifyRequesterRejectedAsync(
        string requestNo,
        int resourceId,
        string? remarks,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var request = await GetRequestAsync(requestNo, resourceId, cancellationToken);

            if (request is null)
            {
                _logger.LogWarning(
                    "Milestone requester rejection notification skipped because request was not found. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                    requestNo,
                    resourceId);

                return;
            }

            var safeRemarks = string.IsNullOrWhiteSpace(remarks)
                ? "No rejection remarks were provided."
                : remarks.Trim();

            var subject = $"Milestone Request Rejected - {request.RequestNo}";

            var plainText =
                $"Hello {request.RequesterName}, your milestone request {request.RequestNo} " +
                $"({request.RequestTypeDisplay}) was rejected. Remarks: {safeRemarks}";

            var html = BuildEmailHtml(
                "Milestone Request Rejected",
                request.RequesterName,
                $"""
                <p>Your milestone workflow request was rejected.</p>

                {BuildRequestSummaryHtml(request)}

                <div style="margin-top:18px;padding:14px;border-left:4px solid #dc2626;background:#fef2f2;border-radius:8px;">
                    <p style="margin:0;color:#991b1b;font-size:13px;">
                        <strong>Remarks:</strong> {WebUtility.HtmlEncode(safeRemarks)}
                    </p>
                </div>
                """);

            var sms =
                $"SmartHouse: Milestone request {request.RequestNo} was rejected. Remarks: {TrimSms(safeRemarks, 70)}";

            await SendEmailAndSmsSafeAsync(
                request.RequesterEmail,
                request.RequesterName,
                request.RequesterTel,
                subject,
                plainText,
                html,
                sms,
                cancellationToken);

            _logger.LogInformation(
                "Milestone requester rejection notification completed. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to notify milestone requester rejection. RequestNo: {RequestNo}, ResourceId: {ResourceId}",
                requestNo,
                resourceId);
        }
    }

    private async Task<MilestoneRequestNotificationInfo?> GetRequestAsync(
        string requestNo,
        int resourceId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(requestNo))
            return null;

        const string sql = """
            SELECT
                t.reqno AS RequestNo,
                @ResourceId AS ResourceId,
                t.projectid AS ProjectId,
                t.milestonecode AS MilestoneCode,
                COALESCE(NULLIF(TRIM(t.milestonename), ''), NULLIF(TRIM(pm.milestonename), ''), t.milestonecode) AS MilestoneName,
                t.requesttype AS RequestType,
                t.remarks AS Remarks,
                t.workflowcode AS WorkflowCode,
                t.preparedby AS PreparedByUserId,
                t.requestdate AS RequestDate,

                COALESCE(NULLIF(TRIM(u.fullname), ''), NULLIF(TRIM(u.username), ''), u.userid, t.preparedby) AS RequesterName,
                u.email AS RequesterEmail,
                u.tel AS RequesterTel,
                u.appcode AS AppCode,
                u.databasecode AS DatabaseCode,

                (
                    SELECT COUNT(1)
                    FROM tempprojectmilestonetaskrequest d
                    WHERE d.reqno = t.reqno
                ) AS TaskCount

            FROM tempprojectmilestonerequest t

            LEFT JOIN projectmilestones pm
                ON pm.projectid = t.projectid
               AND pm.milestonecode = t.milestonecode

            LEFT JOIN users u
                ON u.userid = t.preparedby

            WHERE t.reqno = @RequestNo

            ORDER BY t.requestdate DESC, t.autonumber DESC
            LIMIT 1;
            """;

        var request = await _db.QueryFirstOrDefaultAsync<MilestoneRequestNotificationInfo>(
            sql,
            new
            {
                RequestNo = requestNo.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        if (request is not null)
        {
            request.RequestTypeDisplay = GetRequestTypeDisplay(request.RequestType);
            request.TaskSummary = BuildTaskSummary(request.RequestType, request.TaskCount);
        }

        return request;
    }

    private async Task<IReadOnlyList<ApproverNotificationInfo>> GetApproversByRoleAsync(
        string roleCode,
        string? appCode,
        string? databaseCode,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<ApproverNotificationInfo>();

        const string sql = """
            SELECT
                userid AS UserId,
                COALESCE(NULLIF(TRIM(fullname), ''), NULLIF(TRIM(username), ''), userid) AS FullName,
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

        return rows
            .Where(x => !string.IsNullOrWhiteSpace(x.Email) || !string.IsNullOrWhiteSpace(x.Tel))
            .ToList();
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
                    "Milestone workflow email failed. Email: {Email}, Subject: {Subject}, Error: {Error}",
                    email,
                    subject,
                    emailResult.Message);
            }
        }

        if (!string.IsNullOrWhiteSpace(tel))
        {
            var smsResult = await _smsSender.SendAsync(
                new SmsMessage
                {
                    PhoneNumber = tel.Trim(),
                    Message = TrimSms(sms, 155)
                },
                cancellationToken);

            if (!smsResult.Succeeded)
            {
                _logger.LogWarning(
                    "Milestone workflow SMS failed. Tel: {Tel}, Error: {Error}",
                    tel,
                    smsResult.Message);
            }
        }

        if (string.IsNullOrWhiteSpace(email) && string.IsNullOrWhiteSpace(tel))
        {
            _logger.LogWarning(
                "Milestone workflow notification skipped because recipient has no email or phone. RecipientName: {Name}, Subject: {Subject}",
                name,
                subject);
        }
    }

    private static string BuildEmailHtml(
        string title,
        string recipientName,
        string body)
    {
        return $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#f4f7fb;padding:24px;">
            <div style="max-width:680px;margin:0 auto;background:#ffffff;border-radius:14px;padding:0;border:1px solid #e5e7eb;overflow:hidden;">
                <div style="background:#111827;padding:22px 28px;">
                    <div style="font-size:12px;letter-spacing:.08em;text-transform:uppercase;color:#9ca3af;font-weight:700;">
                        SmartHouse Workflow Notification
                    </div>
                    <h2 style="margin:6px 0 0;color:#ffffff;font-size:22px;line-height:1.25;">
                        {WebUtility.HtmlEncode(title)}
                    </h2>
                </div>

                <div style="padding:26px 28px;">
                    <p style="margin:0 0 16px;color:#111827;font-size:14px;">
                        Hello <strong>{WebUtility.HtmlEncode(recipientName)}</strong>,
                    </p>

                    {body}

                    <p style="font-size:12px;color:#64748b;margin:26px 0 0;border-top:1px solid #e5e7eb;padding-top:16px;">
                        This is an automated SmartHouse notification. Please do not reply to this email.
                    </p>
                </div>
            </div>
        </div>
        """;
    }

    private static string BuildRequestSummaryHtml(MilestoneRequestNotificationInfo request)
    {
        return $"""
        <table style="width:100%;border-collapse:collapse;margin-top:14px;font-size:13px;">
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;width:32%;">
                    Request No
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.RequestNo)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Request Type
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.RequestTypeDisplay)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Project
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.ProjectId)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Milestone
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.MilestoneCode)} - {WebUtility.HtmlEncode(request.MilestoneName)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Task Scope
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.TaskSummary)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Requested By
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {WebUtility.HtmlEncode(request.RequesterName)}
                </td>
            </tr>
            <tr>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;background:#f8fafc;color:#64748b;font-weight:700;">
                    Request Date
                </td>
                <td style="padding:10px 12px;border:1px solid #e5e7eb;color:#111827;font-weight:600;">
                    {request.RequestDate:dd MMM yyyy HH:mm}
                </td>
            </tr>
        </table>
        """;
    }

    private static string GetRequestTypeDisplay(string? requestType)
    {
        return requestType switch
        {
            MilestoneWorkflow.RequestTypeTaskLink => "Task Link",
            MilestoneWorkflow.RequestTypeTaskRemoval => "Task Removal",
            MilestoneWorkflow.RequestTypeCompletion => "Milestone Completion",
            MilestoneWorkflow.RequestTypeReopen => "Milestone Reopen",
            _ => string.IsNullOrWhiteSpace(requestType) ? "Milestone Request" : requestType.Trim()
        };
    }

    private static string BuildTaskSummary(string? requestType, int taskCount)
    {
        if (requestType?.Equals(MilestoneWorkflow.RequestTypeTaskLink, StringComparison.OrdinalIgnoreCase) == true)
            return taskCount == 1 ? "1 task proposed for linking" : $"{taskCount} tasks proposed for linking";

        if (requestType?.Equals(MilestoneWorkflow.RequestTypeTaskRemoval, StringComparison.OrdinalIgnoreCase) == true)
            return taskCount == 1 ? "1 task proposed for removal" : $"{taskCount} tasks proposed for removal";

        return taskCount > 0
            ? $"{taskCount} task detail record(s)"
            : "No task detail records required";
    }

    private static string TrimSms(string? value, int maxLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var text = value.Trim();

        if (text.Length <= maxLength)
            return text;

        return text[..Math.Max(0, maxLength - 3)] + "...";
    }

    private sealed class MilestoneRequestNotificationInfo
    {
        public string RequestNo { get; set; } = string.Empty;

        public int ResourceId { get; set; }

        public string ProjectId { get; set; } = string.Empty;

        public string MilestoneCode { get; set; } = string.Empty;

        public string MilestoneName { get; set; } = string.Empty;

        public string RequestType { get; set; } = string.Empty;

        public string RequestTypeDisplay { get; set; } = string.Empty;

        public string? Remarks { get; set; }

        public string WorkflowCode { get; set; } = string.Empty;

        public string PreparedByUserId { get; set; } = string.Empty;

        public string RequesterName { get; set; } = string.Empty;

        public string RequesterEmail { get; set; } = string.Empty;

        public string RequesterTel { get; set; } = string.Empty;

        public string AppCode { get; set; } = string.Empty;

        public string DatabaseCode { get; set; } = string.Empty;

        public DateTime RequestDate { get; set; }

        public int TaskCount { get; set; }

        public string TaskSummary { get; set; } = string.Empty;
    }

    private sealed class ApproverNotificationInfo
    {
        public string UserId { get; set; } = string.Empty;

        public string FullName { get; set; } = string.Empty;

        public string Email { get; set; } = string.Empty;

        public string Tel { get; set; } = string.Empty;
    }
}