using Dapper;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Models;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Integration.Repositories;

public sealed partial class ExecutionIntegrationRepository
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    public Task<ExecutionNotificationPlan?>
        GetNotificationPlanAsync(
            string databaseCode,
            Guid eventId,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid execution event ID is required.",
                nameof(eventId));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT plansnapshotjson
                    FROM executionnotificationplan
                    WHERE eventid = @EventId
                    LIMIT 1;
                    """;

                var storedJson =
                    await connection
                        .QueryFirstOrDefaultAsync<string>(
                            new CommandDefinition(
                                sql,
                                new
                                {
                                    EventId = eventId.ToString("D")
                                },
                                transaction,
                                cancellationToken: token));

                if (string.IsNullOrWhiteSpace(storedJson))
                    return null;

                try
                {
                    var plan = JsonSerializer.Deserialize<
                        ExecutionNotificationPlan>(
                            storedJson,
                            JsonOptions);

                    if (plan is null || plan.EventId != eventId)
                    {
                        throw new InvalidOperationException(
                            $"Notification plan for event " +
                            $"{eventId:D} is invalid.");
                    }

                    return plan;
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException(
                        $"Notification plan for event " +
                        $"{eventId:D} is invalid JSON.",
                        ex);
                }
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionNotificationPlan>
        GetOrCreateNotificationPlanAsync(
            string databaseCode,
            Guid eventId,
            string companyCode,
            string proposedPlanJson,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(proposedPlanJson);

        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid execution event ID is required.",
                nameof(eventId));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string insertSql = """
                    INSERT IGNORE INTO
                        executionnotificationplan
                    (
                        eventid,
                        companycode,
                        planstatus,
                        plansnapshotjson,
                        createdatutc,
                        updatedatutc
                    )
                    VALUES
                    (
                        @EventId,
                        @CompanyCode,
                        'Planned',
                        @PlanSnapshotJson,
                        UTC_TIMESTAMP(6),
                        UTC_TIMESTAMP(6)
                    );
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        insertSql,
                        new
                        {
                            EventId = eventId.ToString("D"),
                            CompanyCode =
                                NormalizeCompany(companyCode),
                            PlanSnapshotJson =
                                proposedPlanJson
                        },
                        transaction,
                        cancellationToken: token));

                const string loadSql = """
                    SELECT plansnapshotjson
                    FROM executionnotificationplan
                    WHERE eventid = @EventId
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var storedJson =
                    await connection
                        .QuerySingleOrDefaultAsync<string>(
                            new CommandDefinition(
                                loadSql,
                                new
                                {
                                    EventId =
                                        eventId.ToString("D")
                                },
                                transaction,
                                cancellationToken:
                                    token));

                if (string.IsNullOrWhiteSpace(storedJson))
                {
                    throw new InvalidOperationException(
                        $"Notification plan for event " +
                        $"{eventId:D} could not be loaded.");
                }

                ExecutionNotificationPlan? plan;

                try
                {
                    plan = JsonSerializer.Deserialize<
                        ExecutionNotificationPlan>(
                            storedJson,
                            JsonOptions);
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException(
                        $"Notification plan for event " +
                        $"{eventId:D} is invalid JSON.",
                        ex);
                }

                if (plan is null ||
                    plan.EventId != eventId)
                {
                    throw new InvalidOperationException(
                        $"Notification plan for event " +
                        $"{eventId:D} is invalid.");
                }

                return plan;
            },
            connectionName: databaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task MarkNotificationPlanCompletedAsync(
        string databaseCode,
        Guid eventId,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid execution event ID is required.",
                nameof(eventId));
        }

        return ExecuteRequiredAsync(
            databaseCode,
            """
            UPDATE executionnotificationplan
            SET
                planstatus = 'Completed',
                updatedatutc = UTC_TIMESTAMP(6)
            WHERE eventid = @EventId;
            """,
            new
            {
                EventId = eventId.ToString("D")
            },
            $"Notification plan for event {eventId:D} " +
            "was not found.",
            cancellationToken);
    }

    public Task<ExecutionNotificationDispatchRecord>
        EnsureNotificationAsync(
            string databaseCode,
            ExecutionNotificationMaterializationRequest request,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(request);

        if (request.Event.EventId == Guid.Empty)
        {
            throw new ArgumentException(
                "A valid event ID is required.",
                nameof(request));
        }

        if (string.IsNullOrWhiteSpace(
                request.NotificationId))
        {
            throw new ArgumentException(
                "Notification ID is required.",
                nameof(request));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string dispatchInsertSql = """
                    INSERT IGNORE INTO
                        executionnotificationdispatch
                    (
                        eventid,
                        policyid,
                        policyversion,
                        recipientresourceid,
                        notificationid,
                        companycode,
                        eventtype,
                        categorycode,
                        targetscopecode,
                        recipientstrategycode,
                        policysnapshotjson,
                        dispatchstatus,
                        lastattemptatutc,
                        attemptcount,
                        createdatutc,
                        updatedatutc
                    )
                    VALUES
                    (
                        @EventId,
                        @PolicyId,
                        @PolicyVersion,
                        @RecipientResourceId,
                        @NotificationId,
                        @CompanyCode,
                        @EventType,
                        @CategoryCode,
                        @TargetScopeCode,
                        @RecipientStrategyCode,
                        @PolicySnapshotJson,
                        'Pending',
                        UTC_TIMESTAMP(6),
                        1,
                        UTC_TIMESTAMP(6),
                        UTC_TIMESTAMP(6)
                    );
                    """;

                var inserted =
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            dispatchInsertSql,
                            new
                            {
                                EventId =
                                    request.Event.EventId
                                        .ToString("D"),
                                request.Policy.PolicyId,
                                request.Policy.PolicyVersion,
                                RecipientResourceId =
                                    request.Recipient.ResourceId,
                                request.NotificationId,
                                CompanyCode =
                                    request.Identity.CompanyCode,
                                request.Event.EventType,
                                CategoryCode =
                                    request.Policy.CategoryCode,
                                TargetScopeCode =
                                    request.Policy.TargetScopeCode,
                                request.Policy
                                    .RecipientStrategyCode,
                                request.PolicySnapshotJson
                            },
                            transaction,
                            cancellationToken: token));

                if (inserted == 0)
                {
                    const string dispatchAttemptSql = """
                        UPDATE executionnotificationdispatch
                        SET
                            lastattemptatutc =
                                UTC_TIMESTAMP(6),
                            attemptcount =
                                attemptcount + 1,
                            updatedatutc =
                                UTC_TIMESTAMP(6)
                        WHERE eventid = @EventId
                          AND policyid = @PolicyId
                          AND recipientresourceid =
                              @RecipientResourceId;
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            dispatchAttemptSql,
                            new
                            {
                                EventId =
                                    request.Event.EventId
                                        .ToString("D"),
                                request.Policy.PolicyId,
                                RecipientResourceId =
                                    request.Recipient.ResourceId
                            },
                            transaction,
                            cancellationToken: token));
                }

                const string dispatchLoadSql = """
                    SELECT
                        dispatchid AS DispatchId,
                        eventid AS EventId,
                        policyid AS PolicyId,
                        policyversion AS PolicyVersion,
                        recipientresourceid
                            AS RecipientResourceId,
                        notificationid AS NotificationId,
                        dispatchstatus AS DispatchStatus,
                        deliveryjobid AS DeliveryJobId,
                        policysnapshotjson
                            AS PolicySnapshotJson
                    FROM executionnotificationdispatch
                    WHERE eventid = @EventId
                      AND policyid = @PolicyId
                      AND recipientresourceid =
                          @RecipientResourceId
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var dispatch =
                    await connection.QuerySingleAsync<
                        ExecutionNotificationDispatchRecord>(
                            new CommandDefinition(
                                dispatchLoadSql,
                                new
                                {
                                    EventId =
                                        request.Event.EventId
                                            .ToString("D"),
                                    request.Policy.PolicyId,
                                    RecipientResourceId =
                                        request.Recipient
                                            .ResourceId
                                },
                                transaction,
                                cancellationToken:
                                    token));

                ExecutionNotificationPolicySnapshot snapshot;

                try
                {
                    snapshot =
                        JsonSerializer.Deserialize<
                            ExecutionNotificationPolicySnapshot>(
                                dispatch.PolicySnapshotJson,
                                JsonOptions)
                        ?? throw new JsonException(
                            "The policy snapshot was empty.");
                }
                catch (JsonException ex)
                {
                    throw new InvalidOperationException(
                        $"Stored policy snapshot for " +
                        $"notification " +
                        $"'{dispatch.NotificationId}' " +
                        "is invalid.",
                        ex);
                }

                ValidateStoredSnapshot(
                    dispatch,
                    snapshot);

                var nowText = DateTime.UtcNow.ToString(
                    "yyyy-MM-dd HH:mm:ss");

                var providers = snapshot.Channels
                    .Select(channel =>
                        channel.ProviderCode)
                    .ToHashSet(
                        StringComparer.OrdinalIgnoreCase);

                const string notificationSql = """
                    INSERT INTO notifications
                    (
                        notificationid,
                        notificationcode,
                        categorycode,
                        targetscopecode,
                        projectid,
                        projectname,
                        taskid,
                        taskname,
                        subject,
                        bodyhtml,
                        bodyplaintext,
                        sendemail,
                        sendsms,
                        sendsystemnotification,
                        createdby,
                        createddate,
                        status
                    )
                    VALUES
                    (
                        @NotificationId,
                        @NotificationId,
                        @CategoryCode,
                        @TargetScopeCode,
                        @ProjectId,
                        @ProjectName,
                        @TaskId,
                        @TaskName,
                        @Subject,
                        @BodyHtml,
                        @BodyPlainText,
                        @SendEmail,
                        @SendSms,
                        @SendSystem,
                        @CreatedBy,
                        @CreatedDate,
                        'Active'
                    )
                    ON DUPLICATE KEY UPDATE
                        categorycode =
                            VALUES(categorycode),
                        targetscopecode =
                            VALUES(targetscopecode),
                        projectid =
                            VALUES(projectid),
                        projectname =
                            VALUES(projectname),
                        taskid =
                            VALUES(taskid),
                        taskname =
                            VALUES(taskname),
                        subject =
                            VALUES(subject),
                        bodyhtml =
                            VALUES(bodyhtml),
                        bodyplaintext =
                            VALUES(bodyplaintext),
                        sendemail =
                            VALUES(sendemail),
                        sendsms =
                            VALUES(sendsms),
                        sendsystemnotification =
                            VALUES(
                                sendsystemnotification),
                        status = 'Active';
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        notificationSql,
                        new
                        {
                            NotificationId =
                                dispatch.NotificationId,
                            snapshot.CategoryCode,
                            snapshot.TargetScopeCode,
                            ProjectId = EmptyToNull(
                                request.Event.ProjectCode),
                            ProjectName = EmptyToNull(
                                request.Event.ProjectName),
                            TaskId = request.Event.TaskId
                                ?.ToString(),
                            TaskName = EmptyToNull(
                                request.Event.TaskName),
                            snapshot.Content.Subject,
                            snapshot.Content.BodyHtml,
                            snapshot.Content
                                .BodyPlainText,
                            SendEmail =
                                providers.Contains(
                                    ExecutionChannelProviderCodes
                                        .Email)
                                    ? "1"
                                    : "0",
                            SendSms =
                                providers.Contains(
                                    ExecutionChannelProviderCodes
                                        .Sms)
                                    ? "1"
                                    : "0",
                            SendSystem =
                                providers.Contains(
                                    ExecutionChannelProviderCodes
                                        .System)
                                    ? "1"
                                    : "0",
                            CreatedBy =
                                request.SystemActor,
                            CreatedDate = nowText
                        },
                        transaction,
                        cancellationToken: token));

                const string audienceSql = """
                    INSERT INTO notificationaudience
                    (
                        notificationid,
                        resourceid,
                        resourcename,
                        email,
                        phoneno,
                        projectid,
                        taskid,
                        targetscopecode,
                        createdby,
                        createddate,
                        status
                    )
                    VALUES
                    (
                        @NotificationId,
                        @ResourceId,
                        @ResourceName,
                        @Email,
                        @PhoneNo,
                        @ProjectId,
                        @TaskId,
                        @TargetScopeCode,
                        @CreatedBy,
                        @CreatedDate,
                        'Active'
                    )
                    ON DUPLICATE KEY UPDATE
                        resourcename =
                            VALUES(resourcename),
                        email = VALUES(email),
                        phoneno = VALUES(phoneno),
                        projectid =
                            VALUES(projectid),
                        taskid = VALUES(taskid),
                        status = 'Active';
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        audienceSql,
                        new
                        {
                            NotificationId =
                                dispatch.NotificationId,
                            ResourceId =
                                snapshot.Recipient
                                    .ResourceId,
                            ResourceName =
                                snapshot.Recipient
                                    .ResourceName,
                            snapshot.Recipient.Email,
                            PhoneNo =
                                snapshot.Recipient
                                    .PhoneNo,
                            ProjectId = EmptyToNull(
                                request.Event.ProjectCode),
                            TaskId = request.Event.TaskId
                                ?.ToString(),
                            snapshot.TargetScopeCode,
                            CreatedBy =
                                request.SystemActor,
                            CreatedDate = nowText
                        },
                        transaction,
                        cancellationToken: token));

                const string channelSql = """
                    INSERT INTO
                        notificationchannelmapping
                    (
                        notificationid,
                        channelcode,
                        channelname,
                        createdby,
                        createddate,
                        status
                    )
                    VALUES
                    (
                        @NotificationId,
                        @ChannelCode,
                        @ChannelName,
                        @CreatedBy,
                        @CreatedDate,
                        'Active'
                    )
                    ON DUPLICATE KEY UPDATE
                        channelname =
                            VALUES(channelname),
                        status = 'Active';
                    """;

                foreach (var channel in snapshot.Channels)
                {
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            channelSql,
                            new
                            {
                                NotificationId =
                                    dispatch.NotificationId,
                                channel.ChannelCode,
                                ChannelName =
                                    string.IsNullOrWhiteSpace(
                                        channel.ChannelName)
                                        ? channel.ChannelCode
                                        : channel.ChannelName,
                                CreatedBy =
                                    request.SystemActor,
                                CreatedDate = nowText
                            },
                            transaction,
                            cancellationToken: token));
                }

                const string statusSql = """
                    INSERT INTO notificationstatus
                    (
                        notificationid,
                        resourceid,
                        isread,
                        emailsent,
                        smssent,
                        status
                    )
                    VALUES
                    (
                        @NotificationId,
                        @ResourceId,
                        '0',
                        '0',
                        '0',
                        'Active'
                    )
                    ON DUPLICATE KEY UPDATE
                        status =
                            CASE
                                WHEN LOWER(
                                    COALESCE(
                                        status,
                                        ''))
                                    = 'dismissed'
                                    THEN status
                                ELSE 'Active'
                            END;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        statusSql,
                        new
                        {
                            NotificationId =
                                dispatch.NotificationId,
                            ResourceId =
                                snapshot.Recipient
                                    .ResourceId
                        },
                        transaction,
                        cancellationToken: token));

                const string deliverySql = """
                    INSERT INTO
                        executionnotificationdelivery
                    (
                        notificationid,
                        resourceid,
                        channelcode,
                        providercode,
                        isrequired,
                        deliverystatus,
                        deliveredatutc,
                        createdatutc,
                        updatedatutc
                    )
                    VALUES
                    (
                        @NotificationId,
                        @ResourceId,
                        @ChannelCode,
                        @ProviderCode,
                        @IsRequired,
                        @DeliveryStatus,
                        CASE
                            WHEN @DeliveryStatus =
                                 'Delivered'
                                THEN UTC_TIMESTAMP(6)
                            ELSE NULL
                        END,
                        UTC_TIMESTAMP(6),
                        UTC_TIMESTAMP(6)
                    )
                    ON DUPLICATE KEY UPDATE
                        providercode =
                            VALUES(providercode),
                        isrequired =
                            VALUES(isrequired),
                        updatedatutc =
                            UTC_TIMESTAMP(6);
                    """;

                foreach (var channel in snapshot.Channels)
                {
                    var isSystem = string.Equals(
                        channel.ProviderCode,
                        ExecutionChannelProviderCodes.System,
                        StringComparison.OrdinalIgnoreCase);

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            deliverySql,
                            new
                            {
                                NotificationId =
                                    dispatch.NotificationId,
                                ResourceId =
                                    snapshot.Recipient
                                        .ResourceId,
                                channel.ChannelCode,
                                channel.ProviderCode,
                                IsRequired =
                                    channel.IsRequired
                                        ? 1
                                        : 0,
                                DeliveryStatus =
                                    isSystem
                                        ? ExecutionNotificationDeliveryStatuses
                                            .Delivered
                                        : ExecutionNotificationDeliveryStatuses
                                            .Pending
                            },
                            transaction,
                            cancellationToken: token));
                }

                const string materializedSql = """
                    UPDATE executionnotificationdispatch
                    SET
                        dispatchstatus =
                            CASE
                                WHEN dispatchstatus IN
                                     ('Queued', 'Completed', 'Failed')
                                    THEN dispatchstatus
                                ELSE 'Materialized'
                            END,
                        lasterrorcode = NULL,
                        lasterror = NULL,
                        updatedatutc =
                            UTC_TIMESTAMP(6)
                    WHERE dispatchid = @DispatchId;
                    """;

                await connection.ExecuteAsync(
                    new CommandDefinition(
                        materializedSql,
                        new
                        {
                            dispatch.DispatchId
                        },
                        transaction,
                        cancellationToken: token));

                return await connection.QuerySingleAsync<
                    ExecutionNotificationDispatchRecord>(
                        new CommandDefinition(
                            dispatchLoadSql,
                            new
                            {
                                EventId =
                                    request.Event.EventId
                                        .ToString("D"),
                                request.Policy.PolicyId,
                                RecipientResourceId =
                                    request.Recipient.ResourceId
                            },
                            transaction,
                            cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task MarkDispatchQueuedAsync(
        string databaseCode,
        string notificationId,
        string jobId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(notificationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(jobId);

        return ExecuteRequiredAsync(
            databaseCode,
            """
            UPDATE executionnotificationdispatch
            SET
                dispatchstatus =
                    CASE
                        WHEN dispatchstatus IN
                             ('Completed', 'Failed')
                            THEN dispatchstatus
                        ELSE 'Queued'
                    END,
                deliveryjobid =
                    CASE
                        WHEN dispatchstatus IN
                             ('Completed', 'Failed')
                            THEN deliveryjobid
                        ELSE @JobId
                    END,
                deliveryqueuedatutc =
                    CASE
                        WHEN dispatchstatus IN
                             ('Completed', 'Failed')
                            THEN deliveryqueuedatutc
                        ELSE UTC_TIMESTAMP(6)
                    END,
                updatedatutc =
                    UTC_TIMESTAMP(6)
            WHERE notificationid =
                @NotificationId;
            """,
            new
            {
                NotificationId =
                    notificationId.Trim(),
                JobId = jobId.Trim()
            },
            $"Dispatch row for notification " +
            $"'{notificationId}' was not found.",
            cancellationToken);
    }

    public Task<ExecutionNotificationDeliveryBundle?>
        GetDeliveryBundleAsync(
            string databaseCode,
            string notificationId,
            string resourceId,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(notificationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string headerSql = """
                    SELECT
                        n.notificationid
                            AS NotificationId,
                        a.resourceid AS ResourceId,
                        COALESCE(
                            a.resourcename,
                            '') AS ResourceName,
                        COALESCE(a.email, '')
                            AS Email,
                        COALESCE(a.phoneno, '')
                            AS PhoneNo,
                        COALESCE(n.subject, '')
                            AS Subject,
                        COALESCE(n.bodyhtml, '')
                            AS BodyHtml,
                        COALESCE(
                            n.bodyplaintext,
                            '') AS BodyPlainText
                    FROM notifications n
                    INNER JOIN notificationaudience a
                        ON a.notificationid =
                           n.notificationid
                       AND a.resourceid =
                           @ResourceId
                    WHERE n.notificationid =
                          @NotificationId
                    LIMIT 1;
                    """;

                var header =
                    await connection
                        .QueryFirstOrDefaultAsync<
                            ExecutionNotificationDeliveryBundle>(
                            new CommandDefinition(
                                headerSql,
                                new
                                {
                                    NotificationId =
                                        notificationId.Trim(),
                                    ResourceId =
                                        resourceId.Trim()
                                },
                                transaction,
                                cancellationToken:
                                    token));

                if (header is null)
                    return null;

                const string channelSql = """
                    SELECT
                        d.channelcode
                            AS ChannelCode,
                        COALESCE(
                            m.channelname,
                            d.channelcode)
                            AS ChannelName,
                        d.providercode
                            AS ProviderCode,
                        d.isrequired
                            AS IsRequired
                    FROM executionnotificationdelivery d
                    LEFT JOIN notificationchannelmapping m
                        ON m.notificationid =
                           d.notificationid
                       AND m.channelcode =
                           d.channelcode
                    WHERE d.notificationid =
                          @NotificationId
                      AND d.resourceid =
                          @ResourceId
                    ORDER BY d.channelcode;
                    """;

                var channels =
                    await connection.QueryAsync<
                        ExecutionNotificationPolicyChannel>(
                            new CommandDefinition(
                                channelSql,
                                new
                                {
                                    NotificationId =
                                        notificationId.Trim(),
                                    ResourceId =
                                        resourceId.Trim()
                                },
                                transaction,
                                cancellationToken:
                                    token));

                return header with
                {
                    Channels = channels.ToArray()
                };
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionDeliveryLease>
        TryAcquireDeliveryAsync(
            string databaseCode,
            string notificationId,
            string resourceId,
            string channelCode,
            string providerCode,
            string workerId,
            TimeSpan leaseDuration,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(notificationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(channelCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(providerCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(workerId);

        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string selectSql = """
                    SELECT
                        deliverystatus
                            AS DeliveryStatus,
                        attemptcount
                            AS AttemptCount,
                        lockeduntilutc
                            AS LockedUntilUtc
                    FROM executionnotificationdelivery
                    WHERE notificationid =
                          @NotificationId
                      AND resourceid =
                          @ResourceId
                      AND channelcode =
                          @ChannelCode
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var row =
                    await connection
                        .QueryFirstOrDefaultAsync<
                            DeliveryRow>(
                            new CommandDefinition(
                                selectSql,
                                new
                                {
                                    NotificationId =
                                        notificationId.Trim(),
                                    ResourceId =
                                        resourceId.Trim(),
                                    ChannelCode =
                                        channelCode.Trim()
                                },
                                transaction,
                                cancellationToken:
                                    token));

                if (row is null)
                {
                    throw new InvalidOperationException(
                        "The execution notification " +
                        "delivery row was not found.");
                }

                if (row.DeliveryStatus is
                    ExecutionNotificationDeliveryStatuses.Delivered or
                    ExecutionNotificationDeliveryStatuses.Skipped or
                    ExecutionNotificationDeliveryStatuses.DeadLetter)
                {
                    return new ExecutionDeliveryLease
                    {
                        AlreadyTerminal = true,
                        AttemptCount =
                            row.AttemptCount
                    };
                }

                if (string.Equals(
                        row.DeliveryStatus,
                        ExecutionNotificationDeliveryStatuses
                            .Processing,
                        StringComparison.OrdinalIgnoreCase) &&
                    row.LockedUntilUtc.HasValue &&
                    EnsureUtc(
                        row.LockedUntilUtc.Value) >
                    DateTime.UtcNow)
                {
                    return new ExecutionDeliveryLease
                    {
                        Busy = true,
                        AttemptCount =
                            row.AttemptCount
                    };
                }

                var lockToken = Guid.NewGuid();

                const string updateSql = """
                    UPDATE executionnotificationdelivery
                    SET
                        providercode =
                            @ProviderCode,
                        deliverystatus =
                            'Processing',
                        attemptcount =
                            attemptcount + 1,
                        lockedby = @WorkerId,
                        locktoken = @LockToken,
                        lockeduntilutc =
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL
                                    @LeaseSeconds
                                    SECOND),
                        lastattemptatutc =
                            UTC_TIMESTAMP(6),
                        lasterrorcode = NULL,
                        lasterror = NULL,
                        updatedatutc =
                            UTC_TIMESTAMP(6)
                    WHERE notificationid =
                          @NotificationId
                      AND resourceid =
                          @ResourceId
                      AND channelcode =
                          @ChannelCode;
                    """;

                var affected =
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            updateSql,
                            new
                            {
                                NotificationId =
                                    notificationId.Trim(),
                                ResourceId =
                                    resourceId.Trim(),
                                ChannelCode =
                                    channelCode.Trim(),
                                ProviderCode =
                                    providerCode.Trim(),
                                WorkerId = Limit(
                                    workerId,
                                    150),
                                LockToken =
                                    lockToken.ToString("D"),
                                LeaseSeconds =
                                    Math.Clamp(
                                        (int)Math.Ceiling(
                                            leaseDuration
                                                .TotalSeconds),
                                        1,
                                        86400)
                            },
                            transaction,
                            cancellationToken:
                                token));

                if (affected != 1)
                {
                    throw new InvalidOperationException(
                        "The delivery lease could not " +
                        "be acquired.");
                }

                return new ExecutionDeliveryLease
                {
                    Acquired = true,
                    LockToken = lockToken,
                    AttemptCount =
                        row.AttemptCount + 1
                };
            },
            connectionName: databaseCode.Trim(),
            isolationLevel: IsolationLevel.ReadCommitted,
            cancellationToken: cancellationToken);
    }

    public Task<bool> RenewDeliveryLeaseAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default)
    {
        if (lockToken == Guid.Empty)
        {
            throw new ArgumentException(
                "A delivery lock token is required.",
                nameof(lockToken));
        }

        if (leaseDuration <= TimeSpan.Zero)
        {
            throw new ArgumentOutOfRangeException(
                nameof(leaseDuration));
        }

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    UPDATE executionnotificationdelivery
                    SET
                        lockeduntilutc =
                            DATE_ADD(
                                UTC_TIMESTAMP(6),
                                INTERVAL @LeaseSeconds SECOND),
                        updatedatutc = UTC_TIMESTAMP(6)
                    WHERE notificationid = @NotificationId
                      AND resourceid = @ResourceId
                      AND channelcode = @ChannelCode
                      AND locktoken = @LockToken
                      AND deliverystatus = 'Processing';
                    """;

                var affected =
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            sql,
                            new
                            {
                                NotificationId =
                                    notificationId.Trim(),
                                ResourceId =
                                    resourceId.Trim(),
                                ChannelCode =
                                    channelCode.Trim(),
                                LockToken =
                                    lockToken.ToString("D"),
                                LeaseSeconds = Math.Clamp(
                                    (int)Math.Ceiling(
                                        leaseDuration.TotalSeconds),
                                    1,
                                    86400)
                            },
                            transaction,
                            cancellationToken: token));

                return affected == 1;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task MarkDeliveryResultAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        Guid lockToken,
        string status,
        string? errorCode,
        string? error,
        CancellationToken cancellationToken = default)
    {
        if (lockToken == Guid.Empty)
        {
            throw new ArgumentException(
                "A delivery lock token is required.",
                nameof(lockToken));
        }

        return ExecuteRequiredAsync(
            databaseCode,
            """
            UPDATE executionnotificationdelivery
            SET
                deliverystatus = @Status,
                deliveredatutc =
                    CASE
                        WHEN @Status =
                             'Delivered'
                            THEN UTC_TIMESTAMP(6)
                        ELSE deliveredatutc
                    END,
                skippedatutc =
                    CASE
                        WHEN @Status =
                             'Skipped'
                            THEN UTC_TIMESTAMP(6)
                        ELSE skippedatutc
                    END,
                lockedby = NULL,
                locktoken = NULL,
                lockeduntilutc = NULL,
                lasterrorcode =
                    @ErrorCode,
                lasterror = @Error,
                updatedatutc =
                    UTC_TIMESTAMP(6)
            WHERE notificationid =
                  @NotificationId
              AND resourceid =
                  @ResourceId
              AND channelcode =
                  @ChannelCode
              AND locktoken =
                  @LockToken
              AND deliverystatus =
                  'Processing';
            """,
            new
            {
                NotificationId =
                    notificationId.Trim(),
                ResourceId =
                    resourceId.Trim(),
                ChannelCode =
                    channelCode.Trim(),
                LockToken =
                    lockToken.ToString("D"),
                Status = status.Trim(),
                ErrorCode =
                    EmptyToNull(errorCode),
                Error = EmptyToNull(
                    Limit(
                        error,
                        MaximumErrorLength))
            },
            $"Delivery lease was lost for " +
            $"{notificationId}/{resourceId}/" +
            $"{channelCode}.",
            cancellationToken);
    }

    public Task UpdateLegacyNotificationStatusAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string providerCode,
        bool delivered,
        CancellationToken cancellationToken = default)
    {
        var email = string.Equals(
            providerCode,
            ExecutionChannelProviderCodes.Email,
            StringComparison.OrdinalIgnoreCase);

        var sms = string.Equals(
            providerCode,
            ExecutionChannelProviderCodes.Sms,
            StringComparison.OrdinalIgnoreCase);

        if (!email && !sms)
            return Task.CompletedTask;

        return ExecuteAsync(
            databaseCode,
            """
            INSERT INTO notificationstatus
            (
                notificationid,
                resourceid,
                isread,
                emailsent,
                emailsentdate,
                smssent,
                smssentdate,
                status
            )
            VALUES
            (
                @NotificationId,
                @ResourceId,
                '0',
                CASE
                    WHEN @IsEmail = 1
                     AND @Delivered = 1
                        THEN '1'
                    ELSE '0'
                END,
                CASE
                    WHEN @IsEmail = 1
                     AND @Delivered = 1
                        THEN DATE_FORMAT(
                            UTC_TIMESTAMP(),
                            '%Y-%m-%d %H:%i:%s')
                    ELSE NULL
                END,
                CASE
                    WHEN @IsSms = 1
                     AND @Delivered = 1
                        THEN '1'
                    ELSE '0'
                END,
                CASE
                    WHEN @IsSms = 1
                     AND @Delivered = 1
                        THEN DATE_FORMAT(
                            UTC_TIMESTAMP(),
                            '%Y-%m-%d %H:%i:%s')
                    ELSE NULL
                END,
                'Active'
            )
            ON DUPLICATE KEY UPDATE
                emailsent =
                    CASE
                        WHEN @IsEmail = 1
                         AND @Delivered = 1
                            THEN '1'
                        ELSE emailsent
                    END,
                emailsentdate =
                    CASE
                        WHEN @IsEmail = 1
                         AND @Delivered = 1
                            THEN DATE_FORMAT(
                                UTC_TIMESTAMP(),
                                '%Y-%m-%d %H:%i:%s')
                        ELSE emailsentdate
                    END,
                smssent =
                    CASE
                        WHEN @IsSms = 1
                         AND @Delivered = 1
                            THEN '1'
                        ELSE smssent
                    END,
                smssentdate =
                    CASE
                        WHEN @IsSms = 1
                         AND @Delivered = 1
                            THEN DATE_FORMAT(
                                UTC_TIMESTAMP(),
                                '%Y-%m-%d %H:%i:%s')
                        ELSE smssentdate
                    END,
                status = 'Active';
            """,
            new
            {
                NotificationId =
                    notificationId.Trim(),
                ResourceId =
                    resourceId.Trim(),
                IsEmail = email ? 1 : 0,
                IsSms = sms ? 1 : 0,
                Delivered = delivered ? 1 : 0
            },
            cancellationToken);
    }

    public Task CompleteDispatchWhenTerminalAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        return ExecuteAsync(
            databaseCode,
            """
            UPDATE executionnotificationdispatch d
            SET
                d.dispatchstatus =
                    CASE
                        WHEN EXISTS
                        (
                            SELECT 1
                            FROM executionnotificationdelivery
                                failed
                            WHERE failed.notificationid =
                                  d.notificationid
                              AND failed.resourceid =
                                  d.recipientresourceid
                              AND failed.providercode
                                  IN ('EMAIL', 'SMS')
                              AND failed.deliverystatus =
                                  'DeadLetter'
                        )
                            THEN 'Failed'
                        ELSE 'Completed'
                    END,
                d.completedatutc =
                    UTC_TIMESTAMP(6),
                d.updatedatutc =
                    UTC_TIMESTAMP(6)
            WHERE d.notificationid =
                  @NotificationId
              AND d.recipientresourceid =
                  @ResourceId
              AND NOT EXISTS
              (
                  SELECT 1
                  FROM executionnotificationdelivery x
                  WHERE x.notificationid =
                        d.notificationid
                    AND x.resourceid =
                        d.recipientresourceid
                    AND x.providercode
                        IN ('EMAIL', 'SMS')
                    AND x.deliverystatus
                        NOT IN
                        (
                            'Delivered',
                            'Skipped',
                            'DeadLetter'
                        )
              );
            """,
            new
            {
                NotificationId =
                    notificationId.Trim(),
                ResourceId =
                    resourceId.Trim()
            },
            cancellationToken);
    }

    private static void ValidateStoredSnapshot(
        ExecutionNotificationDispatchRecord dispatch,
        ExecutionNotificationPolicySnapshot snapshot)
    {
        if (snapshot.PolicyId != dispatch.PolicyId ||
            snapshot.PolicyVersion !=
                dispatch.PolicyVersion ||
            string.IsNullOrWhiteSpace(
                snapshot.CategoryCode) ||
            string.IsNullOrWhiteSpace(
                snapshot.TargetScopeCode) ||
            string.IsNullOrWhiteSpace(
                snapshot.Recipient.ResourceId) ||
            snapshot.Channels.Count == 0)
        {
            throw new InvalidOperationException(
                $"Stored policy snapshot for " +
                $"notification " +
                $"'{dispatch.NotificationId}' " +
                "is incomplete or inconsistent.");
        }
    }

    private sealed class DeliveryRow
    {
        public string DeliveryStatus { get; init; }
            = string.Empty;

        public int AttemptCount { get; init; }

        public DateTime? LockedUntilUtc { get; init; }
    }
}
