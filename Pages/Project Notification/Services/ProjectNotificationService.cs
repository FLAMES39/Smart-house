using SmartHouse.Modules.BackgroundJobs.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Dtos;
using SmartHouse.Modules.Security.Authentication.Notifications.Hub;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Project_Notification.Dtos;
using System.Data;
using System.Net;
using System.Text.RegularExpressions;
using System.Threading;

namespace SmartHouse.Pages.Project_Notification.Services;

public sealed class ProjectNotificationService : IProjectNotificationService
{
    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<ProjectNotificationService> _logger;
    private readonly INotificationCenterRealtimeNotifier _realtimeNotifier;
    private readonly IBackgroundJobQueue _backgroundJobQueue;
    public ProjectNotificationService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IEmailSender emailSender, IBackgroundJobQueue backgroundJobQueue,
        ISmsSender smsSender, INotificationCenterRealtimeNotifier realtimeNotifier,
        ILogger<ProjectNotificationService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
        _smsSender = smsSender ?? throw new ArgumentNullException(nameof(smsSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        _backgroundJobQueue = backgroundJobQueue ?? throw new ArgumentNullException(nameof(backgroundJobQueue));
        _realtimeNotifier = realtimeNotifier ?? throw new ArgumentNullException(nameof(realtimeNotifier));
    }

    public async Task<IReadOnlyList<NotificationCategoryDto>> GetActiveCategoriesAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                categorycode AS CategoryCode,
                categoryname AS CategoryName,
                description AS Description,
                status AS Status
            FROM notificationcategories
            WHERE LOWER(COALESCE(status, '')) = 'active'
            ORDER BY categoryname;
            """;

        var rows = await _db.QueryAsync<NotificationCategoryDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<NotificationTargetScopeDto>> GetActiveTargetScopesAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                scopecode AS ScopeCode,
                scopename AS ScopeName,
                description AS Description,
                status AS Status,
                requiresproject AS RequiresProject,
                requirestask AS RequiresTask,
                requiresresource AS RequiresResource,
                targetallresources AS TargetAllResources
            FROM notificationtargetscopes
            WHERE LOWER(COALESCE(status, '')) = 'active'
            ORDER BY scopename;
            """;

        var rows = await _db.QueryAsync<NotificationTargetScopeDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<NotificationDeliveryChannelDto>> GetActiveDeliveryChannelsAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                channelcode AS ChannelCode,
                channelname AS ChannelName,
                description AS Description,
                status AS Status
            FROM notificationdeliverychannels
            WHERE LOWER(COALESCE(status, '')) = 'active'
            ORDER BY channelname;
            """;

        var rows = await _db.QueryAsync<NotificationDeliveryChannelDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<NotificationTokenDto>> GetActiveTokensAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                autonumber AS AutoNumber,
                tokencode AS TokenCode,
                tokenname AS TokenName,
                description AS Description,
                status AS Status
            FROM notificationtokens
            WHERE LOWER(COALESCE(status, '')) = 'active'
            ORDER BY tokenname;
            """;

        var rows = await _db.QueryAsync<NotificationTokenDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationLookupDto>> GetProjectsAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                projectid AS Code,
                projectname AS Name
            FROM projects
            WHERE COALESCE(projectid, '') <> ''
            ORDER BY projectname;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationLookupDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationLookupDto>> GetTasksByProjectAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            return Array.Empty<ProjectNotificationLookupDto>();

        const string sql = """
            SELECT
                id AS Code,
                name AS Name
            FROM tasks
            WHERE projectid = @ProjectId
              AND COALESCE(id, '') <> ''
            ORDER BY name;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationLookupDto>(
            sql,
            new { ProjectId = projectId.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                CAST(resourceid AS CHAR) AS Code,
                COALESCE(NULLIF(TRIM(resourcename), ''), CONCAT('Resource ', resourceid)) AS Name
            FROM resources
            WHERE resourceid IS NOT NULL
            ORDER BY resourcename;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationLookupDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesByProjectAsync(
        string projectId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            return Array.Empty<ProjectNotificationLookupDto>();

        const string sql = """
            SELECT DISTINCT
                CAST(r.resourceid AS CHAR) AS Code,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS Name
            FROM resources r
            WHERE r.resourceid IS NOT NULL
              AND (
                    r.projectcode = @ProjectId
                    OR CAST(r.projectcode AS CHAR) = @ProjectId
                  )
            ORDER BY Name;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationLookupDto>(
            sql,
            new { ProjectId = projectId.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationLookupDto>> GetResourcesByTaskAsync(
        string taskId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(taskId))
            return Array.Empty<ProjectNotificationLookupDto>();

        const string sql = """
            SELECT DISTINCT
                CAST(r.resourceid AS CHAR) AS Code,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS Name
            FROM assignments a
            INNER JOIN resources r
                ON r.resourceid = a.ResourceId
            WHERE CAST(a.TaskId AS CHAR) = @TaskId
            ORDER BY Name;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationLookupDto>(
            sql,
            new { TaskId = taskId.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<ProjectNotificationCreateResult> CreateNotificationAsync(ProjectNotificationCreateRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var currentUser = await GetAuthenticatedUserAsync();
        var normalized = NormalizeAndValidateCreateRequest(request);

        await ValidateTargetScopeAsync(
            normalized,
            cancellationToken);
        var notificationId = await GenerateNotificationIdAsync(cancellationToken);

        try
        {
            await InsertNotificationAsync(
               notificationId,
               normalized,
               currentUser.UserId,
               cancellationToken);

            await InsertAudienceRuleAsync(
                notificationId,
                normalized,
                currentUser.UserId,
                cancellationToken);

            await InsertChannelMappingsAsync(
                notificationId,
                normalized.DeliveryChannelCodes,
                currentUser.UserId,
                cancellationToken);

            var realtimeRecipients = await ResolveRecipientsAsync(normalized, cancellationToken);

            await _realtimeNotifier.NotifyResourcesAsync(
                realtimeRecipients.Select(x => x.ResourceId.ToString()),
                "NTF_CREATED",
                notificationId,
                cancellationToken);

            //_ = Task.Run(async () =>
            //{
            //    try
            //    {
            //        await DispatchExternalChannelsSafelyAsync(
            //            notificationId,
            //            normalized,
            //            CancellationToken.None);
            //    }
            //    catch (Exception ex)
            //    {
            //        _logger.LogError(
            //            ex,
            //            "Background email/SMS dispatch failed. NotificationId: {NotificationId}",
            //            notificationId);
            //    }
            //});
            _backgroundJobQueue.EnqueueNotificationDelivery(notificationId);

            return ProjectNotificationCreateResult.Success(notificationId);
            //return ProjectNotificationCreateResult.Success(notificationId);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to create project notification. NotificationId: {NotificationId}, CreatedBy: {CreatedBy}",
                notificationId,
                currentUser.UserId);

            return ProjectNotificationCreateResult.Failed(ex.Message);
        }
    }

    public async Task<IReadOnlyList<ProjectNotificationListItem>> GetNotificationHistoryAsync(
        CancellationToken cancellationToken = default)
    {
        const string sql = """
            SELECT
                n.autonumber AS AutoNumber,
                n.notificationid AS NotificationId,
                n.categorycode AS CategoryCode,
                COALESCE(c.categoryname, n.categorycode) AS CategoryName,
                a.targetscopecode AS TargetScopeCode,
                COALESCE(s.scopename, a.targetscopecode) AS TargetScopeName,
                a.projectid AS ProjectId,
                p.projectname AS ProjectName,
                a.taskid AS TaskId,
                t.name AS TaskName,
                a.resourceid AS ResourceId,
                r.resourcename AS ResourceName,
                n.subject AS Subject,
                n.bodyplaintext AS BodyPlainText,
                CASE
                    WHEN n.attachment IS NULL THEN 0
                    ELSE 1
                END AS HasAttachment,
                STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,
                STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
                n.createdby AS CreatedBy,
                n.status AS Status
            FROM notifications n
            LEFT JOIN notificationcategories c
                ON c.categorycode = n.categorycode
            LEFT JOIN notificationaudience a
                ON a.notificationid = n.notificationid
            LEFT JOIN notificationtargetscopes s
                ON s.scopecode = a.targetscopecode
            LEFT JOIN projects p
                ON p.projectid = a.projectid
            LEFT JOIN tasks t
                ON t.id = a.taskid
            LEFT JOIN resources r
                ON r.resourceid = a.resourceid
            ORDER BY n.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationListItem>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<ProjectNotificationListItem>> GetVisibleNotificationsForCurrentResourceAsync(
        CancellationToken cancellationToken = default)
    {
        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return Array.Empty<ProjectNotificationListItem>();

        const string sql = """
            SELECT DISTINCT
                n.autonumber AS AutoNumber,
                n.notificationid AS NotificationId,
                n.categorycode AS CategoryCode,
                COALESCE(c.categoryname, n.categorycode) AS CategoryName,
                a.targetscopecode AS TargetScopeCode,
                COALESCE(s.scopename, a.targetscopecode) AS TargetScopeName,
                a.projectid AS ProjectId,
                p.projectname AS ProjectName,
                a.taskid AS TaskId,
                t.name AS TaskName,
                a.resourceid AS ResourceId,
                r.resourcename AS ResourceName,
                n.subject AS Subject,
                n.bodyplaintext AS BodyPlainText,
                CASE
                    WHEN n.attachment IS NULL THEN 0
                    ELSE 1
                END AS HasAttachment,
                STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,
                STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
                n.createdby AS CreatedBy,
                n.status AS Status
            FROM notifications n
            INNER JOIN notificationchannelmapping cm
                ON cm.notificationid = n.notificationid
               AND cm.channelcode = 'SYSTEM'
               AND LOWER(COALESCE(cm.status, '')) = 'active'
            INNER JOIN notificationaudience a
                ON a.notificationid = n.notificationid
               AND LOWER(COALESCE(a.status, '')) = 'active'
            LEFT JOIN notificationcategories c
                ON c.categorycode = n.categorycode
            LEFT JOIN notificationtargetscopes s
                ON s.scopecode = a.targetscopecode
            LEFT JOIN projects p
                ON p.projectid = a.projectid
            LEFT JOIN tasks t
                ON t.id = a.taskid
            LEFT JOIN resources r
                ON r.resourceid = a.resourceid
            WHERE LOWER(COALESCE(n.status, '')) = 'active'
              AND (
                    n.expirydate IS NULL
                    OR n.expirydate = ''
                    OR STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') >= UTC_TIMESTAMP()
                  )
              AND (
                    COALESCE(s.targetallresources, '0') IN ('1', 'true', 'yes')

                    OR (
                        COALESCE(s.requiresresource, '0') IN ('1', 'true', 'yes')
                        AND a.resourceid = @ResourceId
                    )

                    OR (
                        COALESCE(s.requiresproject, '0') IN ('1', 'true', 'yes')
                        AND EXISTS
                        (
                            SELECT 1
                            FROM resources rr
                            WHERE rr.resourceid = @ResourceId
                              AND rr.projectcode = a.projectid
                        )
                    )

                    OR (
                        COALESCE(s.requirestask, '0') IN ('1', 'true', 'yes')
                        AND EXISTS
                        (
                            SELECT 1
                            FROM assignments aa
                            WHERE aa.ResourceId = @ResourceId
                              AND aa.TaskId = CAST(a.taskid AS UNSIGNED)
                        )
                    )
                  )
            ORDER BY n.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationListItem>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    //public async Task<ProjectNotificationDetailDto?> GetNotificationDetailAsync(string notificationId,CancellationToken cancellationToken = default)
    //{
    //    if (string.IsNullOrWhiteSpace(notificationId))
    //        return null;

    //    var currentUser = await GetAuthenticatedUserAsync();
    //    int.TryParse(currentUser.UserId, out var resourceId);

    //    const string sql = """
    //        SELECT
    //            n.notificationid AS NotificationId,
    //            n.categorycode AS CategoryCode,
    //            COALESCE(c.categoryname, n.categorycode) AS CategoryName,
    //            a.targetscopecode AS TargetScopeCode,
    //            COALESCE(s.scopename, a.targetscopecode) AS TargetScopeName,
    //            a.projectid AS ProjectId,
    //            p.projectname AS ProjectName,
    //            a.taskid AS TaskId,
    //            t.name AS TaskName,
    //            a.resourceid AS ResourceId,
    //            r.resourcename AS ResourceName,
    //            n.subject AS Subject,
    //            n.bodyhtml AS BodyHtml,
    //            n.bodyplaintext AS BodyPlainText,
    //            n.attachmentname AS AttachmentName,
    //            n.attachmentcontenttype AS AttachmentContentType,
    //            n.attachmentcontent AS AttachmentContent,
    //            STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,
    //            STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
    //            n.createdby AS CreatedBy,
    //            n.status AS Status,
    //            CASE
    //                WHEN ns.isread = '1' THEN 1
    //                ELSE 0
    //            END AS IsRead,
    //            STR_TO_DATE(ns.readdate, '%Y-%m-%d %H:%i:%s') AS ReadDate,
    //            STR_TO_DATE(ns.lastvieweddate, '%Y-%m-%d %H:%i:%s') AS LastViewedDate
    //        FROM notifications n
    //        LEFT JOIN notificationcategories c
    //            ON c.categorycode = n.categorycode
    //        LEFT JOIN notificationaudience a
    //            ON a.notificationid = n.notificationid
    //        LEFT JOIN notificationtargetscopes s
    //            ON s.scopecode = a.targetscopecode
    //        LEFT JOIN projects p
    //            ON p.projectid = a.projectid
    //        LEFT JOIN tasks t
    //            ON t.id = a.taskid
    //        LEFT JOIN resources r
    //            ON r.resourceid = a.resourceid
    //        LEFT JOIN notificationstatus ns
    //            ON ns.notificationid = n.notificationid
    //           AND ns.resourceid = @ResourceId
    //        WHERE n.notificationid = @NotificationId
    //        LIMIT 1;
    //        """;

    //    var detail = await _db.QueryFirstOrDefaultAsync<ProjectNotificationDetailDto>(
    //        sql,
    //        new
    //        {
    //            NotificationId = notificationId.Trim(),
    //            ResourceId = resourceId
    //        },
    //        cancellationToken: cancellationToken);

    //    if (detail is not null && resourceId > 0)
    //    {
    //        await MarkAsReadAsync(
    //            new ProjectNotificationReadRequest
    //            {
    //                NotificationId = notificationId.Trim(),
    //                ResourceId = resourceId
    //            },
    //            cancellationToken);
    //    }

    //    return detail;
    //}
    public async Task<ProjectNotificationDetailDto?> GetNotificationDetailAsync(string notificationId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
            return null;

        var currentUser = await GetAuthenticatedUserAsync();
        int.TryParse(currentUser.UserId, out var resourceId);

        const string sql = """
        SELECT
            n.notificationid AS NotificationId,
            n.categorycode AS CategoryCode,
            COALESCE(c.categoryname, n.categorycode) AS CategoryName,
            a.targetscopecode AS TargetScopeCode,
            COALESCE(s.scopename, a.targetscopecode) AS TargetScopeName,
            a.projectid AS ProjectId,
            p.projectname AS ProjectName,
            a.taskid AS TaskId,
            t.name AS TaskName,
            a.resourceid AS ResourceId,
            r.resourcename AS ResourceName,
            n.subject AS Subject,
            n.bodyhtml AS BodyHtml,
            n.bodyplaintext AS BodyPlainText,
            n.attachmentname AS AttachmentName,
            n.attachmentcontenttype AS AttachmentContentType,
            n.attachment AS AttachmentContent,
            STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,
            STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
            n.createdby AS CreatedBy,
            n.status AS Status,
            CASE
                WHEN ns.isread = '1' THEN 1
                ELSE 0
            END AS IsRead,
            STR_TO_DATE(ns.readdate, '%Y-%m-%d %H:%i:%s') AS ReadDate
        FROM notifications n
        LEFT JOIN notificationcategories c
            ON c.categorycode = n.categorycode
        LEFT JOIN notificationaudience a
            ON a.notificationid = n.notificationid
        LEFT JOIN notificationtargetscopes s
            ON s.scopecode = a.targetscopecode
        LEFT JOIN projects p
            ON p.projectid = a.projectid
        LEFT JOIN tasks t
            ON t.id = a.taskid
        LEFT JOIN resources r
            ON r.resourceid = a.resourceid
        LEFT JOIN notificationstatus ns
            ON ns.notificationid = n.notificationid
           AND ns.resourceid = @ResourceId
        WHERE n.notificationid = @NotificationId
        LIMIT 1;
        """;

        var detail = await _db.QueryFirstOrDefaultAsync<ProjectNotificationDetailDto>(
            sql,
            new
            {
                NotificationId = notificationId.Trim(),
                ResourceId = resourceId
            },
            cancellationToken: cancellationToken);

        if (detail is not null && resourceId > 0)
        {
            await MarkAsReadAsync(
                new ProjectNotificationReadRequest
                {
                    NotificationId = notificationId.Trim(),
                    ResourceId = resourceId
                },
                cancellationToken);
        }

        return detail;
    }

    public async Task MarkAsReadAsync(ProjectNotificationReadRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.NotificationId) || request.ResourceId <= 0)
            return;

        const string sql = """
        INSERT INTO notificationstatus
        (
            notificationid,
            resourceid,
            isread,
            readdate,
            status
        )
        VALUES
        (
            @NotificationId,
            @ResourceId,
            '1',
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Active'
        )
        ON DUPLICATE KEY UPDATE
            isread = '1',
            readdate = COALESCE(readdate, DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
            status = 'Active';
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                NotificationId = request.NotificationId.Trim(),
                ResourceId = request.ResourceId
            },
            cancellationToken: cancellationToken);
    }
    public async Task DismissAsync(ProjectNotificationReadRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        if (string.IsNullOrWhiteSpace(request.NotificationId) || request.ResourceId <= 0)
            return;

        const string sql = """
        INSERT INTO notificationstatus
        (
            notificationid,
            resourceid,
            isread,
            readdate,
            status
        )
        VALUES
        (
            @NotificationId,
            @ResourceId,
            '1',
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Dismissed'
        )
        ON DUPLICATE KEY UPDATE
            isread = '1',
            readdate = COALESCE(readdate, DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')),
            status = 'Dismissed';
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                NotificationId = request.NotificationId.Trim(),
                ResourceId = request.ResourceId
            },
            cancellationToken: cancellationToken);
    }

    private async Task InsertNotificationAsync(string notificationId,ProjectNotificationCreateRequest request,string createdBy,CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO notifications
            (
                notificationid,
                categorycode,
                subject,
                bodyhtml,
                bodyplaintext,
                attachmentname,
                attachmentcontenttype,
                attachment,
                expirydate,
                createdby,
                createddate,
                status
            )
            VALUES
            (
                @NotificationId,
                @CategoryCode,
                @Subject,
                @BodyHtml,
                @BodyPlainText,
                @AttachmentName,
                @AttachmentContentType,
                @Attachment,
                @ExpiryDate,
                @CreatedBy,
                DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
                'Active'
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                NotificationId = notificationId,
                request.CategoryCode,
                request.Subject,
                request.BodyHtml,
                request.BodyPlainText,
                request.AttachmentName,
                request.AttachmentContentType,
                Attachment = request.AttachmentContent,
                ExpiryDate = request.ExpiryDate.HasValue
                    ? request.ExpiryDate.Value.ToString("yyyy-MM-dd HH:mm:ss")
                    : null,
                CreatedBy = createdBy
            },
            cancellationToken: cancellationToken);
    }

    private async Task InsertAudienceRuleAsync(
        string notificationId,
        ProjectNotificationCreateRequest request,
        string createdBy,
        CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO notificationaudience
            (
                notificationid,
                targetscopecode,
                projectid,
                taskid,
                resourceid,
                createdby,
                createddate,
                status
            )
            VALUES
            (
                @NotificationId,
                @TargetScopeCode,
                @ProjectId,
                @TaskId,
                @ResourceId,
                @CreatedBy,
                DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
                'Active'
            );
            """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                NotificationId = notificationId,
                request.TargetScopeCode,
                request.ProjectId,
                request.TaskId,
                request.ResourceId,
                CreatedBy = createdBy
            },
            cancellationToken: cancellationToken);
    }

    private async Task InsertChannelMappingsAsync(string notificationId,IEnumerable<string> channelCodes,string createdBy,CancellationToken cancellationToken)
    {
        const string sql = """
            INSERT INTO notificationchannelmapping
            (
                notificationid,
                channelcode,
                createdby,
                createddate,
                status
            )
            VALUES
            (
                @NotificationId,
                @ChannelCode,
                @CreatedBy,
                DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
                'Active'
            );
            """;

        foreach (var channelCode in channelCodes.Distinct(StringComparer.OrdinalIgnoreCase))
        {
            await _db.ExecuteAsync(
                sql,
                new
                {
                    NotificationId = notificationId,
                    ChannelCode = channelCode.Trim().ToUpperInvariant(),
                    CreatedBy = createdBy
                },
                cancellationToken: cancellationToken);
        }
    }

    private async Task DispatchExternalChannelsSafelyAsync(string notificationId,ProjectNotificationCreateRequest request,CancellationToken cancellationToken)
    {
        var channels = request.DeliveryChannelCodes
            .Select(x => x.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!channels.Contains("EMAIL") && !channels.Contains("SMS"))
            return;

        var recipients = await ResolveRecipientsAsync(request, cancellationToken);

        foreach (var recipient in recipients)
        {
            var personalizedHtml = ApplyTokens(request.BodyHtml, recipient);
            var personalizedText = ApplyTokens(request.BodyPlainText, recipient);

            if (channels.Contains("EMAIL"))
            {
                await SendEmailSafeAsync(notificationId, request.Subject, personalizedHtml, personalizedText, recipient, cancellationToken);
            }

            if (channels.Contains("SMS"))
            {
                await SendSmsSafeAsync(notificationId, personalizedText, recipient, cancellationToken);
            }
        }
    }
    public async Task DispatchNotificationChannelsAsync(string notificationId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(notificationId))
            return;

        var request = await GetNotificationDeliveryRequestAsync(
            notificationId,
            cancellationToken);

        if (request is null)
        {
            _logger.LogWarning(
                "Hangfire notification delivery skipped. NotificationId not found: {NotificationId}",
                notificationId);

            return;
        }

        await DispatchExternalChannelsSafelyAsync(
            notificationId,
            request,
            cancellationToken);
    }
    private async Task<ProjectNotificationCreateRequest?> GetNotificationDeliveryRequestAsync(string notificationId,CancellationToken cancellationToken)
    {
        const string notificationSql = """
            SELECT
                n.categorycode AS CategoryCode,
                a.targetscopecode AS TargetScopeCode,
                a.projectid AS ProjectId,
                a.taskid AS TaskId,
                CAST(a.resourceid AS SIGNED) AS ResourceId,
                n.subject AS Subject,
                n.bodyhtml AS BodyHtml,
                n.bodyplaintext AS BodyPlainText,
                n.attachmentname AS AttachmentName,
                n.attachmentcontenttype AS AttachmentContentType,
                n.attachment AS AttachmentContent,
                STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,
                n.createdby AS CreatedBy
            FROM notifications n
            LEFT JOIN notificationaudience a
                ON a.notificationid = n.notificationid
               AND LOWER(COALESCE(a.status, '')) = 'active'
            WHERE n.notificationid = @NotificationId
              AND LOWER(COALESCE(n.status, '')) = 'active'
            LIMIT 1;
            """;

        var request = await _db.QueryFirstOrDefaultAsync<ProjectNotificationCreateRequest>(
            notificationSql,
            new { NotificationId = notificationId.Trim() },
            cancellationToken: cancellationToken);

        if (request is null)
            return null;

        const string channelsSql = """
            SELECT channelcode
            FROM notificationchannelmapping
            WHERE notificationid = @NotificationId
              AND LOWER(COALESCE(status, '')) = 'active';
            """;

        var channels = await _db.QueryAsync<string>(
            channelsSql,
            new { NotificationId = notificationId.Trim() },
            cancellationToken: cancellationToken);

        request.DeliveryChannelCodes = channels
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        return request;
    }
    public async Task DispatchResourceMessageChannelsAsync(
        string messageId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return;

        var message = await GetResourceMessageDeliveryAsync(
            messageId,
            cancellationToken);

        if (message is null)
        {
            _logger.LogWarning(
                "Hangfire resource message delivery skipped. MessageId not found: {MessageId}",
                messageId);

            return;
        }

        var channels = message.DeliveryChannelCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        if (!channels.Contains("EMAIL") && !channels.Contains("SMS"))
            return;

        foreach (var recipient in message.Recipients)
        {
            if (channels.Contains("EMAIL"))
            {
                await SendEmailSafeAsync(
                    message.MessageId,
                    message.Subject,
                    message.BodyHtml,
                    message.BodyPlainText,
                    recipient,
                    cancellationToken);
            }

            if (channels.Contains("SMS"))
            {
                await SendSmsSafeAsync(
                    message.MessageId,
                    message.BodyPlainText,
                    recipient,
                    cancellationToken);
            }
        }
    }

    public async Task CleanupExpiredNotificationsAsync(CancellationToken cancellationToken = default)
    {
        const string sql = """
            UPDATE notifications
            SET status = 'Expired'
            WHERE LOWER(COALESCE(status, '')) = 'active'
              AND expirydate IS NOT NULL
              AND expirydate <> ''
              AND STR_TO_DATE(expirydate, '%Y-%m-%d %H:%i:%s') < UTC_TIMESTAMP();
            """;

        await _db.ExecuteAsync(
            sql,
            cancellationToken: cancellationToken);
    }
    private async Task<IReadOnlyList<ProjectNotificationRecipientDto>> ResolveRecipientsAsync(
        ProjectNotificationCreateRequest request,
        CancellationToken cancellationToken)
    {
        var scope = await GetTargetScopeByCodeAsync(
            request.TargetScopeCode,
            cancellationToken);

        if (scope is null)
            throw new InvalidOperationException(
                $"Target scope '{request.TargetScopeCode}' was not found.");

        if (IsEnabled(scope.TargetAllResources))
            return await ResolveAllResourcesAsync(cancellationToken);

        if (IsEnabled(scope.RequiresResource))
            return await ResolveResourceRecipientAsync(
                request.ResourceId,
                cancellationToken);

        if (IsEnabled(scope.RequiresTask))
            return await ResolveTaskRecipientsAsync(
                request.TaskId,
                cancellationToken);

        if (IsEnabled(scope.RequiresProject))
            return await ResolveProjectRecipientsAsync(
                request.ProjectId,
                cancellationToken);

        throw new InvalidOperationException(
            $"Target scope '{request.TargetScopeCode}' does not have a valid recipient resolution configuration.");
    }
    private static bool IsEnabled(string? value)
    {
        return string.Equals(value, "1", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "true", StringComparison.OrdinalIgnoreCase)
            || string.Equals(value, "yes", StringComparison.OrdinalIgnoreCase);
    }
    private async Task<IReadOnlyList<ProjectNotificationRecipientDto>> ResolveResourceRecipientAsync(
        int? resourceId,
        CancellationToken cancellationToken)
    {
        if (resourceId is null or <= 0)
            return Array.Empty<ProjectNotificationRecipientDto>();

        const string sql = """
            SELECT
                r.resourceid AS ResourceId,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
                COALESCE(r.contactemail, '') AS Email,
                COALESCE(r.phoneno, '') AS PhoneNo
            FROM resources r
            WHERE r.resourceid = @ResourceId
            LIMIT 1;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationRecipientDto>(
            sql,
            new { ResourceId = resourceId.Value },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<IReadOnlyList<ProjectNotificationRecipientDto>> ResolveProjectRecipientsAsync(string? projectId,CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(projectId))
            return Array.Empty<ProjectNotificationRecipientDto>();

        const string sql = """
            SELECT DISTINCT
                r.resourceid AS ResourceId,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
                COALESCE(r.contactemail, '') AS Email,
                COALESCE(r.phoneno, '') AS PhoneNo,
                p.projectid AS ProjectId,
                p.projectname AS ProjectName
            FROM resources r
            LEFT JOIN projects p
                ON p.projectid = CAST(r.projectcode AS CHAR)
            WHERE CAST(r.projectcode AS CHAR) = @ProjectId
            ORDER BY ResourceName;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationRecipientDto>(
            sql,
            new { ProjectId = projectId.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<IReadOnlyList<ProjectNotificationRecipientDto>> ResolveTaskRecipientsAsync(
        string? taskId,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(taskId))
            return Array.Empty<ProjectNotificationRecipientDto>();

        const string sql = """
            SELECT DISTINCT
                r.resourceid AS ResourceId,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
                COALESCE(r.contactemail, '') AS Email,
                COALESCE(r.phoneno, '') AS PhoneNo,
                t.projectid AS ProjectId,
                p.projectname AS ProjectName,
                t.id AS TaskId,
                t.name AS TaskName
            FROM assignments a
            INNER JOIN resources r
                ON r.resourceid = a.ResourceId
            LEFT JOIN tasks t
                ON t.id = CAST(a.TaskId AS CHAR)
            LEFT JOIN projects p
                ON p.projectid = t.projectid
            WHERE CAST(a.TaskId AS CHAR) = @TaskId
            ORDER BY ResourceName;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationRecipientDto>(
            sql,
            new { TaskId = taskId.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task<IReadOnlyList<ProjectNotificationRecipientDto>> ResolveAllResourcesAsync(
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                r.resourceid AS ResourceId,
                COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
                COALESCE(r.contactemail, '') AS Email,
                COALESCE(r.phoneno, '') AS PhoneNo
            FROM resources r
            WHERE r.resourceid IS NOT NULL
            ORDER BY ResourceName;
            """;

        var rows = await _db.QueryAsync<ProjectNotificationRecipientDto>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    private async Task SendEmailSafeAsync(
        string notificationId,
        string subject,
        string html,
        string plainText,
        ProjectNotificationRecipientDto recipient,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(recipient.Email))
            return;

        var result = await _emailSender.SendAsync(
            new EmailMessage
            {
                ToEmail = recipient.Email,
                ToName = recipient.ResourceName,
                Subject = subject,
                HtmlBody = html,
                PlainTextBody = plainText
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "Project notification email failed. NotificationId: {NotificationId}, ResourceId: {ResourceId}, Email: {Email}, Error: {Error}",
                notificationId,
                recipient.ResourceId,
                recipient.Email,
                result.Message);
        }
    }

    private async Task SendSmsSafeAsync(
        string notificationId,
        string plainText,
        ProjectNotificationRecipientDto recipient,
        CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(recipient.PhoneNo))
            return;

        var smsText = StripHtml(plainText);

        if (smsText.Length > 500)
            smsText = smsText[..500];

        var result = await _smsSender.SendAsync(
            new SmsMessage
            {
                PhoneNumber = recipient.PhoneNo,
                Message = smsText
            },
            cancellationToken);

        if (!result.Succeeded)
        {
            _logger.LogWarning(
                "Project notification SMS failed. NotificationId: {NotificationId}, ResourceId: {ResourceId}, PhoneNo: {PhoneNo}, Error: {Error}",
                notificationId,
                recipient.ResourceId,
                recipient.PhoneNo,
                result.Message);
        }
    }

    private static string ApplyTokens(
        string text,
        ProjectNotificationRecipientDto recipient)
    {
        if (string.IsNullOrWhiteSpace(text))
            return string.Empty;

        return text
            .Replace("@ResourceName", recipient.ResourceName, StringComparison.OrdinalIgnoreCase)
            .Replace("@ResourceId", recipient.ResourceId.ToString(), StringComparison.OrdinalIgnoreCase)
            .Replace("@ResourceEmail", recipient.Email, StringComparison.OrdinalIgnoreCase)
            .Replace("@ProjectName", recipient.ProjectName ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("@ProjectId", recipient.ProjectId ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("@TaskName", recipient.TaskName ?? string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("@TaskId", recipient.TaskId ?? string.Empty, StringComparison.OrdinalIgnoreCase);
    }

    private static ProjectNotificationCreateRequest NormalizeAndValidateCreateRequest(
        ProjectNotificationCreateRequest request)
    {
        request.CategoryCode = NormalizeRequired(request.CategoryCode, nameof(request.CategoryCode)).ToUpperInvariant();
        request.TargetScopeCode = NormalizeRequired(request.TargetScopeCode, nameof(request.TargetScopeCode)).ToUpperInvariant();
        request.Subject = NormalizeRequired(request.Subject, nameof(request.Subject));
        request.BodyHtml = request.BodyHtml?.Trim() ?? string.Empty;
        request.BodyPlainText = string.IsNullOrWhiteSpace(request.BodyPlainText)
            ? StripHtml(request.BodyHtml)
            : request.BodyPlainText.Trim();

        request.ProjectId = NormalizeOptional(request.ProjectId);
        request.TaskId = NormalizeOptional(request.TaskId);
        request.AttachmentName = NormalizeOptional(request.AttachmentName);
        request.AttachmentContentType = NormalizeOptional(request.AttachmentContentType);

        request.DeliveryChannelCodes = request.DeliveryChannelCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (request.DeliveryChannelCodes.Count == 0)
            throw new InvalidOperationException("At least one delivery channel is required.");

        //ValidateTargetScopeAsync(request, cancellationToken);

        return request;
    }
    private async Task<NotificationTargetScopeDto?> GetTargetScopeByCodeAsync(string targetScopeCode,CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            autonumber AS AutoNumber,
            scopecode AS ScopeCode,
            scopename AS ScopeName,
            description AS Description,
            status AS Status,
            requiresproject AS RequiresProject,
            requirestask AS RequiresTask,
            requiresresource AS RequiresResource,
            targetallresources AS TargetAllResources
        FROM notificationtargetscopes
        WHERE scopecode = @ScopeCode
          AND LOWER(COALESCE(status, '')) = 'active'
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<NotificationTargetScopeDto>(
            sql,
            new { ScopeCode = targetScopeCode.Trim() },
            cancellationToken: cancellationToken);
    }
    private async Task ValidateTargetScopeAsync(ProjectNotificationCreateRequest request,CancellationToken cancellationToken)
    {
        var scope = await GetTargetScopeByCodeAsync(request.TargetScopeCode,cancellationToken);
        if (scope is null)
            throw new InvalidOperationException(
                $"Target scope '{request.TargetScopeCode}' was not found.");
        if (IsEnabled(scope.RequiresResource) &&
            (request.ResourceId is null or <= 0))
        {
            throw new InvalidOperationException("A resource is required.");
        }

        if (IsEnabled(scope.RequiresProject) &&
            string.IsNullOrWhiteSpace(request.ProjectId))
        {
            throw new InvalidOperationException("A project is required.");
        }

        if (IsEnabled(scope.RequiresTask) &&
            string.IsNullOrWhiteSpace(request.TaskId))
        {
            throw new InvalidOperationException("A task is required.");
        }
    }

    private async Task<string> GenerateNotificationIdAsync(CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT notificationid
            FROM notifications
            WHERE notificationid REGEXP '^NTF[0-9]+$'
            ORDER BY CAST(SUBSTRING(notificationid, 4) AS UNSIGNED) DESC
            LIMIT 1;
            """;

        var lastId = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { },
            cancellationToken: cancellationToken);

        var next = 1;

        if (!string.IsNullOrWhiteSpace(lastId))
        {
            var numericPart = lastId.Trim()[3..];

            if (int.TryParse(numericPart, out var current))
                next = current + 1;
        }

        return $"NTF{next:D6}";
    }
    //public async Task<NotificationCenterView> GetNotificationCenterViewAsync(string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default)
    //{
    //    var resources = await GetNotificationResourceDashboardAsync(
    //        searchText,
    //        cancellationToken);

    //    var inbox = await GetNotificationInboxAsync(
    //        searchText,
    //        unreadOnly,
    //        cancellationToken);

    //    return new NotificationCenterView
    //    {
    //        Resources = resources.ToList(),
    //        InboxItems = inbox.ToList(),
    //        SelectedNotification = null
    //    };
    //}
    public async Task<NotificationCenterView> GetNotificationCenterViewAsync(string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default)
    {
        var currentUser = await GetAuthenticatedUserAsync();
        var isResourceUser = int.TryParse(currentUser.UserId, out var resourceId);
        IReadOnlyList<NotificationResourceDashboardItem> resources =
            await GetNotificationResourceDashboardAsync(
                searchText,
                cancellationToken);

        IReadOnlyList<NotificationInboxItem> inbox =
            await GetNotificationInboxAsync(
                searchText,
                unreadOnly,
                cancellationToken);

        return new NotificationCenterView
        {
            CurrentUserResourceId = isResourceUser ? currentUser.UserId : null,
            IsCurrentUserResource = isResourceUser,
            Resources = resources.ToList(),
            InboxItems = inbox.ToList(),
            SelectedNotification = null
        };
    }
    public async Task<IReadOnlyList<NotificationInboxItem>> GetNotificationInboxAsync(string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default)
    {
        var currentUser = await GetAuthenticatedUserAsync();

        var isResourceUser = int.TryParse(currentUser.UserId, out var resourceId);

        const string sql = """
        SELECT DISTINCT
            n.notificationid AS NotificationId,
            n.subject AS Subject,
            LEFT(COALESCE(n.bodyplaintext, ''), 180) AS BodyPreview,
            COALESCE(c.categoryname, n.categorycode) AS CategoryName,
            COALESCE(n.createdby, '') AS CreatedBy,
            STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
            STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,

            CASE
                WHEN ns.isread = '1' THEN 1
                ELSE 0
            END AS IsRead,

            CASE
                WHEN n.attachment IS NULL THEN 0
                ELSE 1
            END AS HasAttachment,

            COALESCE(ch.channelsummary, '') AS ChannelSummary

        FROM notifications n

        INNER JOIN notificationchannelmapping systemchannel
            ON systemchannel.notificationid = n.notificationid
           AND LOWER(COALESCE(systemchannel.status, '')) = 'active'

        INNER JOIN notificationaudience a
            ON a.notificationid = n.notificationid
           AND LOWER(COALESCE(a.status, '')) = 'active'

        INNER JOIN notificationtargetscopes s
            ON s.scopecode = a.targetscopecode

        LEFT JOIN notificationcategories c
            ON c.categorycode = n.categorycode

        LEFT JOIN notificationstatus ns
            ON ns.notificationid = n.notificationid
           AND ns.resourceid = @ResourceId

        LEFT JOIN
        (
            SELECT
                notificationid,
                GROUP_CONCAT(channelcode ORDER BY channelcode SEPARATOR ', ') AS channelsummary
            FROM notificationchannelmapping
            WHERE LOWER(COALESCE(status, '')) = 'active'
            GROUP BY notificationid
        ) ch
            ON ch.notificationid = n.notificationid

        WHERE LOWER(COALESCE(n.status, '')) = 'active'
          AND (
                n.expirydate IS NULL
                OR n.expirydate = ''
                OR STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') >= UTC_TIMESTAMP()
              )
          AND (
                @IsResourceUser = 0

                OR COALESCE(s.targetallresources, '0') IN ('1', 'true', 'yes')

                OR (
                    COALESCE(s.requiresresource, '0') IN ('1', 'true', 'yes')
                    AND a.resourceid = @ResourceId
                )

                OR (
                    COALESCE(s.requiresproject, '0') IN ('1', 'true', 'yes')
                    AND EXISTS
                    (
                        SELECT 1
                        FROM resources rr
                        WHERE rr.resourceid = @ResourceId
                          AND rr.projectcode = a.projectid
                    )
                )

                OR (
                    COALESCE(s.requirestask, '0') IN ('1', 'true', 'yes')
                    AND EXISTS
                    (
                        SELECT 1
                        FROM assignments aa
                        WHERE aa.ResourceId = @ResourceId
                          AND aa.TaskId = CAST(a.taskid AS UNSIGNED)
                    )
                )
              )
          AND (
                @SearchText IS NULL
                OR @SearchText = ''
                OR n.subject LIKE CONCAT('%', @SearchText, '%')
                OR n.bodyplaintext LIKE CONCAT('%', @SearchText, '%')
                OR c.categoryname LIKE CONCAT('%', @SearchText, '%')
              )
          AND (
                @UnreadOnly = 0
                OR COALESCE(ns.isread, '0') <> '1'
              )

        ORDER BY n.autonumber DESC;
        """;

        var rows = await _db.QueryAsync<NotificationInboxItem>(
            sql,
            new
            {
                ResourceId = isResourceUser ? resourceId : 0,
                IsResourceUser = isResourceUser ? 1 : 0,
                SearchText = searchText?.Trim() ?? string.Empty,
                UnreadOnly = unreadOnly ? 1 : 0
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<IReadOnlyList<NotificationResourceDashboardItem>> GetNotificationResourceDashboardAsync(string? searchText = null,CancellationToken cancellationToken = default)
    {
        const string sql = """
        SELECT
            r.resourceid AS ResourceId,
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
            COALESCE(r.contactemail, '') AS Email,
            COALESCE(r.phoneno, '') AS PhoneNo,
            COALESCE(r.projectcode, '') AS ProjectCode,
            COALESCE(r.resourcestatus, '') AS Status,
            r.picture AS Picture,
            COALESCE(r.picturecontenttype, '') AS PictureContentType,
            COALESCE(ln.notificationid, '') AS LastNotificationId,
            COALESCE(ln.subject, '') AS LastSubject,
            COALESCE(ln.channelsummary, '') AS LastChannelSummary
        FROM resources r
        LEFT JOIN
        (
            SELECT
                x.resourceid,
                x.notificationid,
                x.subject,
                x.channelsummary
            FROM
            (
                SELECT
                    rr.resourceid,
                    n.notificationid,
                    n.subject,
                    GROUP_CONCAT(DISTINCT cm.channelcode ORDER BY cm.channelcode SEPARATOR ', ') AS channelsummary,
                    n.autonumber
                FROM resources rr
                INNER JOIN notificationaudience a
                    ON LOWER(COALESCE(a.status, '')) = 'active'
                INNER JOIN notificationtargetscopes s
                    ON s.scopecode = a.targetscopecode
                INNER JOIN notifications n
                    ON n.notificationid = a.notificationid
                   AND LOWER(COALESCE(n.status, '')) = 'active'
                LEFT JOIN notificationchannelmapping cm
                    ON cm.notificationid = n.notificationid
                   AND LOWER(COALESCE(cm.status, '')) = 'active'
                WHERE
                    COALESCE(s.targetallresources, '0') IN ('1', 'true', 'yes')
                    OR (
                        COALESCE(s.requiresresource, '0') IN ('1', 'true', 'yes')
                        AND a.resourceid = rr.resourceid
                    )
                    OR (
                        COALESCE(s.requiresproject, '0') IN ('1', 'true', 'yes')
                        AND rr.projectcode = a.projectid
                    )
                    OR (
                        COALESCE(s.requirestask, '0') IN ('1', 'true', 'yes')
                        AND EXISTS
                        (
                            SELECT 1
                            FROM assignments aa
                            WHERE aa.ResourceId = rr.resourceid
                              AND aa.TaskId = CAST(a.taskid AS UNSIGNED)
                        )
                    )
                GROUP BY rr.resourceid, n.notificationid, n.subject, n.autonumber
            ) x
            GROUP BY x.resourceid
        ) ln
            ON ln.resourceid = r.resourceid
        WHERE r.resourceid IS NOT NULL
          AND (
                @SearchText IS NULL
                OR @SearchText = ''
                OR r.resourcename LIKE CONCAT('%', @SearchText, '%')
                OR r.contactemail LIKE CONCAT('%', @SearchText, '%')
                OR CAST(r.resourceid AS CHAR) LIKE CONCAT('%', @SearchText, '%')
              )
        ORDER BY r.resourcename;
        """;

        var rows = await _db.QueryAsync<NotificationResourceDashboardItem>(
            sql,
            new { SearchText = searchText?.Trim() ?? string.Empty },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<IReadOnlyList<NotificationInboxItem>> GetResourceMailboxItemsAsync(string mailbox,string? searchText = null,bool unreadOnly = false,CancellationToken cancellationToken = default)
    {
        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return Array.Empty<NotificationInboxItem>();

        mailbox = string.IsNullOrWhiteSpace(mailbox)
            ? NotificationMailboxFolders.Inbox
            : mailbox.Trim().ToUpperInvariant();

        if (mailbox == NotificationMailboxFolders.Inbox)
        {
            var systemInbox = await GetNotificationInboxAsync(searchText, unreadOnly, cancellationToken);
            var directInbox = await GetDirectMessageMailboxAsync(resourceId, NotificationMailboxFolders.Inbox, searchText, unreadOnly, cancellationToken);

            return systemInbox
                .Concat(directInbox)
                .OrderByDescending(x => x.CreatedDate)
                .ToList();
        }

        return await GetDirectMessageMailboxAsync(
            resourceId,
            mailbox,
            searchText,
            unreadOnly,
            cancellationToken);
    }
    private async Task<IReadOnlyList<NotificationInboxItem>> GetDirectMessageMailboxAsync(int resourceId,string folderCode,string? searchText,bool unreadOnly,CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT
                latest.messageid AS NotificationId,
                latest.subject AS Subject,
                LEFT(COALESCE(latest.bodyplaintext, ''), 180) AS BodyPreview,
                COALESCE(c.categoryname, latest.categorycode) AS CategoryName,
                COALESCE(latest.senderresourcename, latest.createdby, '') AS CreatedBy,
                STR_TO_DATE(latest.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
                NULL AS ExpiryDate,

                CASE
                    WHEN latestStatus.isread = '1' THEN 1
                    ELSE 0
                END AS IsRead,

                CASE
                    WHEN latest.attachment IS NULL THEN 0
                    ELSE 1
                END AS HasAttachment,

                COALESCE(ch.channelsummary, 'SYSTEM') AS ChannelSummary

            FROM notificationmessages latest

            INNER JOIN
            (
                SELECT
                    m.conversationid,
                    MAX(m.autonumber) AS LatestAutoNumber
                FROM notificationmessages m
                INNER JOIN notificationmessageuserstatus us
                    ON us.messageid = m.messageid
                   AND us.resourceid = @ResourceId
                   AND us.foldercode = @FolderCode
                   AND LOWER(COALESCE(us.status, '')) = 'active'
                LEFT JOIN notificationcategories c
                    ON c.categorycode = m.categorycode
                WHERE LOWER(COALESCE(m.status, '')) IN ('active', 'sent', 'draft')
                  AND (
                        @SearchText = ''
                        OR m.subject LIKE CONCAT('%', @SearchText, '%')
                        OR m.bodyplaintext LIKE CONCAT('%', @SearchText, '%')
                        OR c.categoryname LIKE CONCAT('%', @SearchText, '%')
                      )
                  AND (
                        @UnreadOnly = 0
                        OR COALESCE(us.isread, '0') <> '1'
                      )
                GROUP BY m.conversationid
            ) grouped
                ON grouped.LatestAutoNumber = latest.autonumber

            INNER JOIN notificationmessageuserstatus latestStatus
                ON latestStatus.messageid = latest.messageid
               AND latestStatus.resourceid = @ResourceId
               AND latestStatus.foldercode = @FolderCode
               AND LOWER(COALESCE(latestStatus.status, '')) = 'active'

            LEFT JOIN notificationcategories c
                ON c.categorycode = latest.categorycode

            LEFT JOIN
            (
                SELECT
                    messageid,
                    GROUP_CONCAT(channelcode ORDER BY channelcode SEPARATOR ', ') AS channelsummary
                FROM notificationmessagechannelmapping
                WHERE LOWER(COALESCE(status, '')) = 'active'
                GROUP BY messageid
            ) ch
                ON ch.messageid = latest.messageid

            ORDER BY latest.autonumber DESC;
            """;

        var rows = await _db.QueryAsync<NotificationInboxItem>(
            sql,
            new
            {
                ResourceId = resourceId.ToString(),
                FolderCode = folderCode,
                SearchText = searchText?.Trim() ?? string.Empty,
                UnreadOnly = unreadOnly ? 1 : 0
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<NotificationMessageSendResult> CreateResourceMessageAsync(NotificationMessageCreateRequest request,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var senderResourceId))
            return NotificationMessageSendResult.Failed("Current user is not linked to a resource.");

        request.Subject = request.Subject?.Trim() ?? string.Empty;
        request.BodyHtml = request.BodyHtml?.Trim() ?? string.Empty;
        request.BodyPlainText = string.IsNullOrWhiteSpace(request.BodyPlainText)
            ? StripHtml(request.BodyHtml)
            : request.BodyPlainText.Trim();

        request.CategoryCode = string.IsNullOrWhiteSpace(request.CategoryCode)
            ? "MEMO"
            : request.CategoryCode.Trim().ToUpperInvariant();

        request.ConversationId = NormalizeOptional(request.ConversationId);
        request.ParentMessageId = NormalizeOptional(request.ParentMessageId);
        request.AttachmentName = NormalizeOptional(request.AttachmentName);
        request.AttachmentContentType = NormalizeOptional(request.AttachmentContentType);

        request.RecipientResourceIds = request.RecipientResourceIds
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        request.DeliveryChannelCodes = request.DeliveryChannelCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        if (request.DeliveryChannelCodes.Count == 0)
            request.DeliveryChannelCodes.Add("SYSTEM");

        if (string.IsNullOrWhiteSpace(request.Subject))
            return NotificationMessageSendResult.Failed("Subject is required.");

        if (string.IsNullOrWhiteSpace(request.BodyHtml) &&
            string.IsNullOrWhiteSpace(request.BodyPlainText))
            return NotificationMessageSendResult.Failed("Message body is required.");

        if (!request.SaveAsDraft && request.RecipientResourceIds.Count == 0)
            return NotificationMessageSendResult.Failed("At least one recipient is required.");

        var sender = await GetResourceRecipientByIdAsync(
            senderResourceId,
            cancellationToken);

        if (sender is null)
            return NotificationMessageSendResult.Failed("Sender resource profile was not found.");

        if (!string.IsNullOrWhiteSpace(request.ParentMessageId) &&
            string.IsNullOrWhiteSpace(request.ConversationId))
        {
            return NotificationMessageSendResult.Failed(
                "ConversationId is required when replying to an existing message.");
        }

        var conversationId = string.IsNullOrWhiteSpace(request.ConversationId)
            ? await GenerateConversationIdAsync(cancellationToken)
            : request.ConversationId.Trim();

        var messageId = await GenerateMessageIdAsync(cancellationToken);

        var status = request.SaveAsDraft ? "Draft" : "Sent";

        NotificationMessageSendResult result;

        try
        {
            result = await _db.ExecuteInTransactionAsync<NotificationMessageSendResult>(
                async (_, transaction, ct) =>
                {
                    await EnsureConversationAsync(
                        conversationId,
                        messageId,
                        request.Subject,
                        sender,
                        ct,
                        transaction);

                    await InsertResourceMessageAsync(
                        messageId,
                        conversationId,
                        request,
                        sender,
                        status,
                        ct,
                        transaction);

                    await InsertMessageChannelsAsync(
                        messageId,
                        conversationId,
                        request.DeliveryChannelCodes,
                        sender.ResourceId.ToString(),
                        ct,
                        transaction);

                    if (request.SaveAsDraft)
                    {
                        await InsertMessageUserStatusAsync(
                            messageId,
                            conversationId,
                            sender.ResourceId.ToString(),
                            NotificationMailboxFolders.Draft,
                            isRead: "1",
                            ct,
                            transaction);
                    }
                    else
                    {
                        await InsertMessageUserStatusAsync(
                            messageId,
                            conversationId,
                            sender.ResourceId.ToString(),
                            NotificationMailboxFolders.Sent,
                            isRead: "1",
                            ct,
                            transaction);

                        foreach (var recipientId in request.RecipientResourceIds)
                        {
                            await InsertMessageRecipientAsync(
                                messageId,
                                conversationId,
                                recipientId,
                                ct,
                                transaction);

                            await InsertMessageUserStatusAsync(
                                messageId,
                                conversationId,
                                recipientId,
                                NotificationMailboxFolders.Inbox,
                                isRead: "0",
                                ct,
                                transaction);
                        }
                    }

                    return NotificationMessageSendResult.Success(messageId, conversationId);
                },
                isolationLevel: IsolationLevel.ReadCommitted,
                cancellationToken: cancellationToken);

            if (result.Succeeded && !request.SaveAsDraft)
            {
                await _realtimeNotifier.NotifyResourcesAsync(
                    request.RecipientResourceIds,
                    "MSG_CREATED",
                    messageId,
                    cancellationToken);

                await _realtimeNotifier.NotifyResourceAsync(
                    sender.ResourceId.ToString(),
                    "MSG_SENT",
                    messageId,
                    cancellationToken);

                _backgroundJobQueue.EnqueueResourceMessageDelivery(messageId);
            }

            return result;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to create resource message. MessageId: {MessageId}, ConversationId: {ConversationId}, SenderResourceId: {SenderResourceId}",
                messageId,
                conversationId,
                senderResourceId);

            return NotificationMessageSendResult.Failed(ex.Message);
        }
    }
    private static Task<string> GenerateConversationIdAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult($"CNV{Guid.NewGuid():N}".ToUpperInvariant());
    }

    private static Task<string> GenerateMessageIdAsync(CancellationToken cancellationToken)
    {
        return Task.FromResult($"MSG{Guid.NewGuid():N}".ToUpperInvariant());
    }

    private async Task<ProjectNotificationRecipientDto?> GetResourceRecipientByIdAsync(int resourceId,CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT
            r.resourceid AS ResourceId,
            COALESCE(NULLIF(TRIM(r.resourcename), ''), CONCAT('Resource ', r.resourceid)) AS ResourceName,
            COALESCE(r.contactemail, '') AS Email,
            COALESCE(r.phoneno, '') AS PhoneNo
        FROM resources r
        WHERE r.resourceid = @ResourceId
        LIMIT 1;
        """;

        return await _db.QueryFirstOrDefaultAsync<ProjectNotificationRecipientDto>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);
    }

    private async Task EnsureConversationAsync(string conversationId,string messageId,string subject,ProjectNotificationRecipientDto sender,CancellationToken cancellationToken, IDbTransaction? transaction = null)
    {
        const string existsSql = """
        SELECT COUNT(1)
        FROM notificationconversations
        WHERE conversationid = @ConversationId;
        """;

        var exists = await _db.QueryFirstOrDefaultAsync<int>(
            existsSql,
            new { ConversationId = conversationId }, transaction: transaction,
            cancellationToken: cancellationToken);

        if (exists > 0)
        {
            const string updateSql = """
            UPDATE notificationconversations
            SET
                lastmessageid = @MessageId,
                lastmessagedate = DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')
            WHERE conversationid = @ConversationId;
            """;

            await _db.ExecuteAsync(
                updateSql,
                new
                {
                    ConversationId = conversationId,
                    MessageId = messageId
                },
                transaction: transaction,
                cancellationToken: cancellationToken);

            return;
        }

        const string insertSql = """
        INSERT INTO notificationconversations
        (
            conversationid,
            conversationcode,
            subject,
            createdbyresourceid,
            createdbyresourcename,
            createddate,
            lastmessageid,
            lastmessagedate,
            status
        )
        VALUES
        (
            @ConversationId,
            @ConversationCode,
            @Subject,
            @CreatedByResourceId,
            @CreatedByResourceName,
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            @MessageId,
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Active'
        );
        """;

        await _db.ExecuteAsync(
            insertSql,
            new
            {
                ConversationId = conversationId,
                ConversationCode = conversationId,
                Subject = subject,
                CreatedByResourceId = sender.ResourceId.ToString(),
                CreatedByResourceName = sender.ResourceName,
                MessageId = messageId
            }, transaction: transaction,
            cancellationToken: cancellationToken);
    }

    private async Task InsertResourceMessageAsync(string messageId,string conversationId,NotificationMessageCreateRequest request,ProjectNotificationRecipientDto sender,string status,
        CancellationToken cancellationToken, IDbTransaction? transaction = null)
    {
        const string sql = """
        INSERT INTO notificationmessages
        (
            messageid,
            messagecode,
            conversationid,
            parentmessageid,
            messagetype,
            categorycode,
            subject,
            bodyhtml,
            bodyplaintext,
            attachmentname,
            attachmentcontenttype,
            attachment,
            senderresourceid,
            senderresourcename,
            senderemail,
            senderphoneno,
            createdby,
            createddate,
            sentdate,
            status
        )
        VALUES
        (
            @MessageId,
            @MessageCode,
            @ConversationId,
            @ParentMessageId,
            @MessageType,
            @CategoryCode,
            @Subject,
            @BodyHtml,
            @BodyPlainText,
            @AttachmentName,
            @AttachmentContentType,
            @Attachment,
            @SenderResourceId,
            @SenderResourceName,
            @SenderEmail,
            @SenderPhoneNo,
            @CreatedBy,
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            CASE WHEN @Status = 'Draft' THEN NULL ELSE DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s') END,
            @Status
        );
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId,
                MessageCode = messageId,
                ConversationId = conversationId,
                request.ParentMessageId,
                MessageType = string.IsNullOrWhiteSpace(request.ParentMessageId) ? "Message" : "Reply",
                request.CategoryCode,
                request.Subject,
                request.BodyHtml,
                request.BodyPlainText,
                request.AttachmentName,
                request.AttachmentContentType,
                Attachment = request.AttachmentContent,
                SenderResourceId = sender.ResourceId.ToString(),
                SenderResourceName = sender.ResourceName,
                SenderEmail = sender.Email,
                SenderPhoneNo = sender.PhoneNo,
                CreatedBy = sender.ResourceId.ToString(),
                Status = status
            }, transaction: transaction,
            cancellationToken: cancellationToken);
    }

    private async Task InsertMessageRecipientAsync(
        string messageId,
        string conversationId,
        string recipientResourceId,
        CancellationToken cancellationToken, IDbTransaction? transaction = null)
    {
        if (!int.TryParse(recipientResourceId, out var parsedRecipientResourceId))
            return;

        var recipient = await GetResourceRecipientByIdAsync(
            parsedRecipientResourceId,
            cancellationToken);

        if (recipient is null)
            return;

        const string sql = """
        INSERT INTO notificationmessagerecipients
        (
            messageid,
            conversationid,
            recipientresourceid,
            recipientresourcename,
            recipientemail,
            recipientphoneno,
            createddate,
            status
        )
        VALUES
        (
            @MessageId,
            @ConversationId,
            @RecipientResourceId,
            @RecipientResourceName,
            @RecipientEmail,
            @RecipientPhoneNo,
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Active'
        );
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId,
                ConversationId = conversationId,
                RecipientResourceId = recipient.ResourceId.ToString(),
                RecipientResourceName = recipient.ResourceName,
                RecipientEmail = recipient.Email,
                RecipientPhoneNo = recipient.PhoneNo
            }, transaction: transaction,
            cancellationToken: cancellationToken);
    }

    private async Task InsertMessageUserStatusAsync(
        string messageId,
        string conversationId,
        string resourceId,
        string folderCode,
        string isRead,
        CancellationToken cancellationToken, IDbTransaction? transaction = null)
    {
        const string sql = """
        INSERT INTO notificationmessageuserstatus
        (
            messageid,
            conversationid,
            resourceid,
            foldercode,
            isread,
            readdate,
            isstarred,
            isflagged,
            isdeleted,
            isjunk,
            createddate,
            status
        )
        VALUES
        (
            @MessageId,
            @ConversationId,
            @ResourceId,
            @FolderCode,
            @IsRead,
            CASE WHEN @IsRead = '1' THEN DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s') ELSE NULL END,
            '0',
            '0',
            '0',
            '0',
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Active'
        );
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId,
                ConversationId = conversationId,
                ResourceId = resourceId,
                FolderCode = folderCode,
                IsRead = isRead
            }, transaction: transaction,
            cancellationToken: cancellationToken);
    }

    private async Task InsertMessageChannelsAsync(
        string messageId,
        string conversationId,
        IEnumerable<string> channelCodes,
        string createdBy,
        CancellationToken cancellationToken, IDbTransaction? transaction = null)
    {
        const string sql = """
        INSERT INTO notificationmessagechannelmapping
        (
            messageid,
            conversationid,
            channelcode,
            channelname,
            createdby,
            createddate,
            status
        )
        VALUES
        (
            @MessageId,
            @ConversationId,
            @ChannelCode,
            @ChannelName,
            @CreatedBy,
            DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'),
            'Active'
        );
        """;

        foreach (var channel in channelCodes
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct())
        {
            await _db.ExecuteAsync(
                sql,
                new
                {
                    MessageId = messageId,
                    ConversationId = conversationId,
                    ChannelCode = channel,
                    ChannelName = channel,
                    CreatedBy = createdBy
                }, transaction: transaction,
                cancellationToken: cancellationToken);
        }
    }
    public async Task MarkMessageAsReadAsync(string messageId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return;

        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return;

        const string sql = """
        UPDATE notificationmessageuserstatus
        SET
            isread = '1',
            readdate = COALESCE(readdate, DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'))
        WHERE messageid = @MessageId
          AND resourceid = @ResourceId
          AND LOWER(COALESCE(status, '')) = 'active';
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId.Trim(),
                ResourceId = resourceId.ToString()
            },
            cancellationToken: cancellationToken);
    }
    public async Task MoveMessageToFolderAsync(string messageId,string folderCode,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId) || string.IsNullOrWhiteSpace(folderCode))
            return;

        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return;

        var normalizedFolder = folderCode.Trim().ToUpperInvariant();
        var allowedFolders = new HashSet<string>(StringComparer.OrdinalIgnoreCase)
        {
            NotificationMailboxFolders.Inbox,
            NotificationMailboxFolders.Sent,
            NotificationMailboxFolders.Draft,
            NotificationMailboxFolders.Deleted,
            NotificationMailboxFolders.Junk
        };

        if (!allowedFolders.Contains(normalizedFolder))
            throw new InvalidOperationException($"Invalid mailbox folder '{folderCode}'.");
        const string sql = """
        UPDATE notificationmessageuserstatus
        SET
            foldercode = @FolderCode,
            isdeleted = CASE WHEN @FolderCode = 'DELETED' THEN '1' ELSE isdeleted END,
            deleteddate = CASE
                WHEN @FolderCode = 'DELETED'
                THEN DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')
                ELSE deleteddate
            END,
            isjunk = CASE WHEN @FolderCode = 'JUNK' THEN '1' ELSE isjunk END,
            junkdate = CASE
                WHEN @FolderCode = 'JUNK'
                THEN DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s')
                ELSE junkdate
            END,
            status = 'Active'
        WHERE messageid = @MessageId
          AND resourceid = @ResourceId;
        """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId.Trim(),
                ResourceId = resourceId.ToString(),
                FolderCode = normalizedFolder
            },
            cancellationToken: cancellationToken);
    }
    public async Task<ProjectNotificationDetailDto?> GetMessageDetailAsync(
        string messageId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return null;

        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return null;

        return await GetMessageDetailByResourceIdAsync(
            messageId,
            resourceId.ToString(),
            cancellationToken);
    }
    public async Task<ProjectNotificationDetailDto?> GetMessageDetailByResourceIdAsync(
    string messageId,
    string resourceId,
    CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return null;

        if (!int.TryParse(resourceId, out var selectedResourceId) || selectedResourceId <= 0)
            return null;

        const string sql = """
    SELECT
        m.messageid AS NotificationId,
        m.categorycode AS CategoryCode,
        COALESCE(c.categoryname, m.categorycode) AS CategoryName,
        'DIRECTMESSAGE' AS TargetScopeCode,

        CASE
            WHEN m.senderresourceid = @ResourceId THEN 'Direct Message'
            ELSE COALESCE(r.recipientresourcename, 'Direct Message')
        END AS TargetScopeName,

        NULL AS ProjectId,
        NULL AS ProjectName,
        NULL AS TaskId,
        NULL AS TaskName,

        CASE
            WHEN m.senderresourceid = @ResourceId THEN CAST(m.senderresourceid AS SIGNED)
            ELSE CAST(r.recipientresourceid AS SIGNED)
        END AS ResourceId,

        CASE
            WHEN m.senderresourceid = @ResourceId THEN m.senderresourcename
            ELSE r.recipientresourcename
        END AS ResourceName,

        m.subject AS Subject,
        m.bodyhtml AS BodyHtml,
        m.bodyplaintext AS BodyPlainText,
        m.attachmentname AS AttachmentName,
        m.attachmentcontenttype AS AttachmentContentType,
        m.attachment AS AttachmentContent,
        m.conversationid AS ConversationId,
        m.parentmessageid AS ParentMessageId,
        m.senderresourceid AS SenderResourceId,
        m.messagetype AS MessageType,
        NULL AS ExpiryDate,
        STR_TO_DATE(m.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
        COALESCE(m.senderresourcename, m.createdby, '') AS CreatedBy,
        m.status AS Status,

        CASE
            WHEN us.isread = '1' THEN 1
            ELSE 0
        END AS IsRead,

        STR_TO_DATE(us.readdate, '%Y-%m-%d %H:%i:%s') AS ReadDate

    FROM notificationmessages m

    LEFT JOIN notificationcategories c
        ON c.categorycode = m.categorycode

    LEFT JOIN notificationmessagerecipients r
        ON r.messageid = m.messageid
       AND r.recipientresourceid = @ResourceId

    LEFT JOIN notificationmessageuserstatus us
        ON us.messageid = m.messageid
       AND us.resourceid = @ResourceId

    WHERE m.messageid = @MessageId
      AND (
            m.senderresourceid = @ResourceId
            OR EXISTS
            (
                SELECT 1
                FROM notificationmessagerecipients rr
                WHERE rr.messageid = m.messageid
                  AND rr.recipientresourceid = @ResourceId
            )
          )

    LIMIT 1;
    """;

        var detail = await _db.QueryFirstOrDefaultAsync<ProjectNotificationDetailDto>(
            sql,
            new
            {
                MessageId = messageId.Trim(),
                ResourceId = selectedResourceId.ToString()
            },
            cancellationToken: cancellationToken);

        if (detail is not null)
        {
            await MarkMessageAsReadForResourceAsync(
                messageId,
                selectedResourceId.ToString(),
                cancellationToken);
        }

        return detail;
    }
    private async Task MarkMessageAsReadForResourceAsync(string messageId,string resourceId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(messageId))
            return;

        if (!int.TryParse(resourceId, out var selectedResourceId) || selectedResourceId <= 0)
            return;

        const string sql = """
    UPDATE notificationmessageuserstatus
    SET
        isread = '1',
        readdate = COALESCE(readdate, DATE_FORMAT(UTC_TIMESTAMP(), '%Y-%m-%d %H:%i:%s'))    WHERE messageid = @MessageId
      AND resourceid = @ResourceId;
    """;

        await _db.ExecuteAsync(
            sql,
            new
            {
                MessageId = messageId.Trim(),
                ResourceId = selectedResourceId.ToString()
            },
            cancellationToken: cancellationToken);
    }
    public async Task<IReadOnlyList<NotificationConversationThreadItem>> GetConversationThreadAsync(string conversationId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
            return Array.Empty<NotificationConversationThreadItem>();

        var currentUser = await GetAuthenticatedUserAsync();

        if (!int.TryParse(currentUser.UserId, out var resourceId))
            return Array.Empty<NotificationConversationThreadItem>();

        const string sql = """
        SELECT
            m.messageid AS MessageId,
            m.conversationid AS ConversationId,
            m.parentmessageid AS ParentMessageId,
            m.subject AS Subject,
            m.bodyhtml AS BodyHtml,
            m.bodyplaintext AS BodyPlainText,
            m.senderresourceid AS SenderResourceId,
            m.attachmentname AS AttachmentName,
            m.attachmentcontenttype AS AttachmentContentType,
            m.attachment AS AttachmentContent,
            m.senderresourcename AS SenderResourceName,
            STR_TO_DATE(m.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
            CASE WHEN m.attachment IS NULL THEN 0 ELSE 1 END AS HasAttachment
        FROM notificationmessages m
        WHERE m.conversationid = @ConversationId
          AND (
                m.senderresourceid = @ResourceId
                OR EXISTS
                (
                    SELECT 1
                    FROM notificationmessagerecipients r
                    WHERE r.messageid = m.messageid
                      AND r.recipientresourceid = @ResourceId
                )
              )
        ORDER BY m.autonumber ASC;
        """;

        var rows = await _db.QueryAsync<NotificationConversationThreadItem>(
            sql,
            new
            {
                ConversationId = conversationId.Trim(),
                ResourceId = resourceId.ToString()
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<IReadOnlyList<NotificationInboxItem>> GetResourceMailboxItemsByResourceIdAsync(
    string resourceId,
    string mailbox,
    string? searchText = null,
    bool unreadOnly = false,
    CancellationToken cancellationToken = default)
    {
        if (!int.TryParse(resourceId, out var selectedResourceId) || selectedResourceId <= 0)
            return Array.Empty<NotificationInboxItem>();

        mailbox = string.IsNullOrWhiteSpace(mailbox)
            ? NotificationMailboxFolders.Inbox
            : mailbox.Trim().ToUpperInvariant();

        if (mailbox == NotificationMailboxFolders.Inbox)
        {
            var systemInbox = await GetNotificationInboxByResourceIdAsync(
                selectedResourceId,
                searchText,
                unreadOnly,
                cancellationToken);

            var directInbox = await GetDirectMessageMailboxAsync(
                selectedResourceId,
                NotificationMailboxFolders.Inbox,
                searchText,
                unreadOnly,
                cancellationToken);

            return systemInbox
                .Concat(directInbox)
                .OrderByDescending(x => x.CreatedDate)
                .ToList();
        }

        return await GetDirectMessageMailboxAsync(
            selectedResourceId,
            mailbox,
            searchText,
            unreadOnly,
            cancellationToken);
    }
    private async Task<IReadOnlyList<NotificationInboxItem>> GetNotificationInboxByResourceIdAsync(
    int resourceId,
    string? searchText = null,
    bool unreadOnly = false,
    CancellationToken cancellationToken = default)
    {
        const string sql = """
        SELECT DISTINCT
            n.notificationid AS NotificationId,
            n.subject AS Subject,
            LEFT(COALESCE(n.bodyplaintext, ''), 180) AS BodyPreview,
            COALESCE(c.categoryname, n.categorycode) AS CategoryName,
            COALESCE(n.createdby, '') AS CreatedBy,
            STR_TO_DATE(n.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
            STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') AS ExpiryDate,

            CASE
                WHEN ns.isread = '1' THEN 1
                ELSE 0
            END AS IsRead,

            CASE
                WHEN n.attachment IS NULL THEN 0
                ELSE 1
            END AS HasAttachment,

            COALESCE(ch.channelsummary, '') AS ChannelSummary

        FROM notifications n

        INNER JOIN notificationchannelmapping systemchannel
            ON systemchannel.notificationid = n.notificationid
           AND systemchannel.channelcode = 'SYSTEM'
           AND LOWER(COALESCE(systemchannel.status, '')) = 'active'

        INNER JOIN notificationaudience a
            ON a.notificationid = n.notificationid
           AND LOWER(COALESCE(a.status, '')) = 'active'

        INNER JOIN notificationtargetscopes s
            ON s.scopecode = a.targetscopecode

        LEFT JOIN notificationcategories c
            ON c.categorycode = n.categorycode

        LEFT JOIN notificationstatus ns
            ON ns.notificationid = n.notificationid
           AND ns.resourceid = @ResourceId

        LEFT JOIN
        (
            SELECT
                notificationid,
                GROUP_CONCAT(channelcode ORDER BY channelcode SEPARATOR ', ') AS channelsummary
            FROM notificationchannelmapping
            WHERE LOWER(COALESCE(status, '')) = 'active'
            GROUP BY notificationid
        ) ch
            ON ch.notificationid = n.notificationid

        WHERE LOWER(COALESCE(n.status, '')) = 'active'
          AND (
                n.expirydate IS NULL
                OR n.expirydate = ''
                OR STR_TO_DATE(n.expirydate, '%Y-%m-%d %H:%i:%s') >= UTC_TIMESTAMP()
              )
          AND (
                COALESCE(s.targetallresources, '0') IN ('1', 'true', 'yes')

                OR (
                    COALESCE(s.requiresresource, '0') IN ('1', 'true', 'yes')
                    AND a.resourceid = @ResourceId
                )

                OR (
                    COALESCE(s.requiresproject, '0') IN ('1', 'true', 'yes')
                    AND EXISTS
                    (
                        SELECT 1
                        FROM resources rr
                        WHERE rr.resourceid = @ResourceId
                          AND rr.projectcode = a.projectid
                    )
                )

                OR (
                    COALESCE(s.requirestask, '0') IN ('1', 'true', 'yes')
                    AND EXISTS
                    (
                        SELECT 1
                        FROM assignments aa
                        WHERE aa.ResourceId = @ResourceId
                          AND aa.TaskId = CAST(a.taskid AS UNSIGNED)
                    )
                )
              )
          AND (
                @SearchText IS NULL
                OR @SearchText = ''
                OR n.subject LIKE CONCAT('%', @SearchText, '%')
                OR n.bodyplaintext LIKE CONCAT('%', @SearchText, '%')
                OR c.categoryname LIKE CONCAT('%', @SearchText, '%')
              )
          AND (
                @UnreadOnly = 0
                OR COALESCE(ns.isread, '0') <> '1'
              )

        ORDER BY n.autonumber DESC;
        """;

        var rows = await _db.QueryAsync<NotificationInboxItem>(
            sql,
            new
            {
                ResourceId = resourceId,
                SearchText = searchText?.Trim() ?? string.Empty,
                UnreadOnly = unreadOnly ? 1 : 0
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    public async Task<IReadOnlyList<NotificationConversationThreadItem>> GetConversationThreadByResourceIdAsync(string conversationId,string resourceId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(conversationId))
            return Array.Empty<NotificationConversationThreadItem>();

        if (!int.TryParse(resourceId, out var selectedResourceId) || selectedResourceId <= 0)
            return Array.Empty<NotificationConversationThreadItem>();

        const string sql = """
        SELECT
            m.messageid AS MessageId,
            m.conversationid AS ConversationId,
            m.parentmessageid AS ParentMessageId,
            m.subject AS Subject,
            m.bodyhtml AS BodyHtml,
            m.bodyplaintext AS BodyPlainText,
            m.senderresourceid AS SenderResourceId,
            m.attachmentname AS AttachmentName,
            m.attachmentcontenttype AS AttachmentContentType,
            m.attachment AS AttachmentContent,
            m.senderresourcename AS SenderResourceName,
            STR_TO_DATE(m.createddate, '%Y-%m-%d %H:%i:%s') AS CreatedDate,
            CASE WHEN m.attachment IS NULL THEN 0 ELSE 1 END AS HasAttachment
        FROM notificationmessages m
        WHERE m.conversationid = @ConversationId
          AND (
                m.senderresourceid = @ResourceId
                OR EXISTS
                (
                    SELECT 1
                    FROM notificationmessagerecipients r
                    WHERE r.messageid = m.messageid
                      AND r.recipientresourceid = @ResourceId
                )
              )
        ORDER BY m.autonumber ASC;
        """;

        var rows = await _db.QueryAsync<NotificationConversationThreadItem>(
            sql,
            new
            {
                ConversationId = conversationId.Trim(),
                ResourceId = selectedResourceId.ToString()
            },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }
    private async Task<ResourceMessageDeliveryEnvelope?> GetResourceMessageDeliveryAsync(
    string messageId,
    CancellationToken cancellationToken)
    {
        const string messageSql = """
    SELECT
        messageid AS MessageId,
        conversationid AS ConversationId,
        subject AS Subject,
        bodyhtml AS BodyHtml,
        bodyplaintext AS BodyPlainText
    FROM notificationmessages
    WHERE messageid = @MessageId
      AND LOWER(COALESCE(status, '')) = 'sent'
    LIMIT 1;
    """;

        var message = await _db.QueryFirstOrDefaultAsync<ResourceMessageDeliveryEnvelope>(
            messageSql,
            new { MessageId = messageId.Trim() },
            cancellationToken: cancellationToken);

        if (message is null)
            return null;

        const string channelsSql = """
    SELECT channelcode
    FROM notificationmessagechannelmapping
    WHERE messageid = @MessageId
      AND LOWER(COALESCE(status, '')) = 'active';
    """;

        var channels = await _db.QueryAsync<string>(
            channelsSql,
            new { MessageId = messageId.Trim() },
            cancellationToken: cancellationToken);

        message.DeliveryChannelCodes = channels
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Select(x => x.Trim().ToUpperInvariant())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToList();

        const string recipientsSql = """
            SELECT
                CAST(recipientresourceid AS SIGNED) AS ResourceId,
                COALESCE(recipientresourcename, '') AS ResourceName,
                COALESCE(recipientemail, '') AS Email,
                COALESCE(recipientphoneno, '') AS PhoneNo
            FROM notificationmessagerecipients
            WHERE messageid = @MessageId
              AND LOWER(COALESCE(status, '')) = 'active';
            """;

        var recipients = await _db.QueryAsync<ProjectNotificationRecipientDto>(
            recipientsSql,
            new { MessageId = messageId.Trim() },
            cancellationToken: cancellationToken);

        message.Recipients = recipients.ToList();

        return message;
    }
    private async Task<CurrentUserContext> GetAuthenticatedUserAsync()
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync();

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        return currentUser;
    }

    private static string NormalizeRequired(string? value, string fieldName)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"{fieldName} is required.");

        return value.Trim();
    }

    private static string? NormalizeOptional(string? value)
    {
        return string.IsNullOrWhiteSpace(value) ? null : value.Trim();
    }

    private static string StripHtml(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var withoutTags = Regex.Replace(value, "<.*?>", " ");
        return WebUtility.HtmlDecode(withoutTags).Trim();
    }
    private sealed class ResourceMessageDeliveryEnvelope
    {
        public string MessageId { get; set; } = string.Empty;
        public string ConversationId { get; set; } = string.Empty;
        public string Subject { get; set; } = string.Empty;
        public string BodyHtml { get; set; } = string.Empty;
        public string BodyPlainText { get; set; } = string.Empty;
        public List<string> DeliveryChannelCodes { get; set; } = new();
        public List<ProjectNotificationRecipientDto> Recipients { get; set; } = new();
    }
}