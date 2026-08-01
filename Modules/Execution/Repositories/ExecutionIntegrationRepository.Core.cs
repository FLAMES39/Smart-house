using Dapper;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Integration.Repositories;

public sealed partial class ExecutionIntegrationRepository
    : IExecutionIntegrationRepository
{
    private const int MaximumErrorLength = 4000;

    private readonly IDatabaseTransactionRunner _transactions;

    public ExecutionIntegrationRepository(
        IDatabaseTransactionRunner transactions)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
    }

    public Task<ExecutionEventData> EnrichEventDataAsync(
        string databaseCode,
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(eventData);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                string projectName = eventData.ProjectName;
                string taskName = eventData.TaskName;

                if (!string.IsNullOrWhiteSpace(
                        eventData.ProjectCode))
                {
                    const string projectSql = """
                        SELECT COALESCE(projectname, '')
                        FROM projects
                        WHERE projectid = @ProjectCode
                        LIMIT 1;
                        """;

                    projectName =
                        FirstNonEmpty(
                            projectName,
                            await connection
                                .QueryFirstOrDefaultAsync<string>(
                                    new CommandDefinition(
                                        projectSql,
                                        new
                                        {
                                            ProjectCode =
                                                eventData
                                                    .ProjectCode
                                        },
                                        transaction,
                                        cancellationToken:
                                            token)),
                            eventData.ProjectCode);
                }

                if (!string.IsNullOrWhiteSpace(
                        eventData.ProjectCode) &&
                    eventData.TaskId.HasValue)
                {
                    const string taskSql = """
                        SELECT COALESCE(name, '')
                        FROM tasks
                        WHERE projectid = @ProjectCode
                          AND id = @TaskId
                        LIMIT 1;
                        """;

                    taskName =
                        FirstNonEmpty(
                            taskName,
                            await connection
                                .QueryFirstOrDefaultAsync<string>(
                                    new CommandDefinition(
                                        taskSql,
                                        new
                                        {
                                            ProjectCode =
                                                eventData
                                                    .ProjectCode,
                                            TaskId =
                                                eventData.TaskId
                                                    .Value
                                                    .ToString()
                                        },
                                        transaction,
                                        cancellationToken:
                                            token)),
                            $"Task {eventData.TaskId.Value}");
                }

                var requestNo = eventData.RequestNo;
                var workflowCode = eventData.WorkflowCode;
                var currentRoleCode =
                    eventData.CurrentRoleCode;
                var requestedByUserId =
                    eventData.RequestedByUserId;

                if (!string.IsNullOrWhiteSpace(requestNo))
                {
                    const string reopenSql = """
                        SELECT
                            COALESCE(workflowcode, '')
                                AS WorkflowCode,
                            COALESCE(currentrolecode, '')
                                AS CurrentRoleCode,
                            COALESCE(lastdecisionrolecode, '')
                                AS LastDecisionRoleCode,
                            COALESCE(requestedbyuserid, '')
                                AS RequestedByUserId
                        FROM taskreopenrequest
                        WHERE requestno = @RequestNo
                        LIMIT 1;
                        """;

                    var reopen =
                        await connection
                            .QueryFirstOrDefaultAsync<
                                ReopenContextRow>(
                                new CommandDefinition(
                                    reopenSql,
                                    new
                                    {
                                        RequestNo =
                                            requestNo
                                    },
                                    transaction,
                                    cancellationToken:
                                        token));

                    if (reopen is not null)
                    {
                        workflowCode = FirstNonEmpty(
                            workflowCode,
                            reopen.WorkflowCode);

                        currentRoleCode = FirstNonEmpty(
                            currentRoleCode,
                            reopen.CurrentRoleCode,
                            reopen.LastDecisionRoleCode);

                        requestedByUserId =
                            FirstNonEmpty(
                                requestedByUserId,
                                reopen.RequestedByUserId);
                    }
                }

                var historyComment = string.Empty;
                var historyReason = string.Empty;

                const string historySql = """
                    SELECT
                        COALESCE(comment, '')
                            AS Comment,
                        COALESCE(metadatajson, '')
                            AS MetadataJson
                    FROM taskexecutionhistory
                    WHERE eventid = @EventId
                    LIMIT 1;
                    """;

                var history =
                    await connection
                        .QueryFirstOrDefaultAsync<
                            ExecutionHistoryContextRow>(
                            new CommandDefinition(
                                historySql,
                                new
                                {
                                    EventId =
                                        eventData.EventId
                                            .ToString("D")
                                },
                                transaction,
                                cancellationToken:
                                    token));

                if (history is not null)
                {
                    historyComment =
                        history.Comment.Trim();

                    historyReason =
                        ExtractLifecycleReason(
                            history.MetadataJson);
                }

                return eventData with
                {
                    ProjectName = projectName,
                    TaskName = taskName,
                    WorkflowCode = workflowCode,
                    CurrentRoleCode = currentRoleCode,
                    RequestedByUserId =
                        requestedByUserId,
                    Reason = FirstNonEmpty(
                        eventData.Reason,
                        historyComment,
                        historyReason),
                    Comment = FirstNonEmpty(
                        eventData.Comment,
                        historyComment)
                };
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<ExecutionIdentityContext> ResolveIdentityAsync(
        string databaseCode,
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(eventData);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var userId = eventData.ActorUserId;

                if (string.IsNullOrWhiteSpace(userId) &&
                    eventData.CommandId.HasValue)
                {
                    const string commandSql = """
                        SELECT
                            COALESCE(requestedbyuserid, '')
                        FROM taskexecutioncommand
                        WHERE commandid = @CommandId
                        LIMIT 1;
                        """;

                    userId =
                        await connection
                            .QueryFirstOrDefaultAsync<string>(
                                new CommandDefinition(
                                    commandSql,
                                    new
                                    {
                                        CommandId =
                                            eventData.CommandId
                                                .Value
                                                .ToString("D")
                                    },
                                    transaction,
                                    cancellationToken:
                                        token))
                        ?? string.Empty;
                }

                if (string.IsNullOrWhiteSpace(userId))
                {
                    return new ExecutionIdentityContext
                    {
                        DisplayName = "System",
                        CompanyCode = "*"
                    };
                }

                const string userSql = """
                    SELECT
                        COALESCE(userid, '') AS UserId,
                        COALESCE(
                            NULLIF(TRIM(fullname), ''),
                            username,
                            userid,
                            'System') AS DisplayName,
                        COALESCE(
                            NULLIF(TRIM(compcode), ''),
                            '*') AS CompanyCode,
                        COALESCE(appcode, '') AS AppCode
                    FROM users
                    WHERE userid = @UserId
                    ORDER BY id DESC
                    LIMIT 1;
                    """;

                var identity =
                    await connection
                        .QueryFirstOrDefaultAsync<
                            ExecutionIdentityContext>(
                            new CommandDefinition(
                                userSql,
                                new
                                {
                                    UserId = userId.Trim()
                                },
                                transaction,
                                cancellationToken: token));

                return identity ??
                    new ExecutionIdentityContext
                    {
                        UserId = userId.Trim(),
                        DisplayName = userId.Trim(),
                        CompanyCode = "*"
                    };
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<IReadOnlyList<ExecutionNotificationPolicy>>
        GetPoliciesAsync(
            string databaseCode,
            string companyCode,
            string eventType,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(eventType);

        return _transactions.ExecuteAsync<
            IReadOnlyList<ExecutionNotificationPolicy>>(
            async (connection, transaction, token) =>
            {
                const string policySql = """
                    SELECT
                        policyid AS PolicyId,
                        policycode AS PolicyCode,
                        companycode AS CompanyCode,
                        eventtype AS EventType,
                        categorycode AS CategoryCode,
                        targetscopecode AS TargetScopeCode,
                        recipientstrategycode
                            AS RecipientStrategyCode,
                        recipientparameter
                            AS RecipientParameter,
                        createnotification
                            AS CreateNotification,
                        prioritylevel AS PriorityLevel,
                        subjecttemplate AS SubjectTemplate,
                        bodyhtmltemplate AS BodyHtmlTemplate,
                        bodyplaintexttemplate
                            AS BodyPlainTextTemplate,
                        isactive AS IsActive,
                        policyversion AS PolicyVersion
                    FROM executionnotificationpolicy
                    WHERE eventtype = @EventType
                      AND isactive = 1
                      AND companycode IN
                          (@CompanyCode, '*')
                    ORDER BY
                        policycode,
                        CASE
                            WHEN companycode = @CompanyCode
                                THEN 0
                            ELSE 1
                        END,
                        prioritylevel,
                        policyid;
                    """;

                var normalizedCompany =
                    NormalizeCompany(companyCode);

                var rows =
                    (await connection.QueryAsync<
                        ExecutionNotificationPolicy>(
                            new CommandDefinition(
                                policySql,
                                new
                                {
                                    EventType =
                                        eventType.Trim(),
                                    CompanyCode =
                                        normalizedCompany
                                },
                                transaction,
                                cancellationToken:
                                    token)))
                    .ToArray();

                // An exact company row overrides a fallback row
                // with the same stable policy code.
                var selected = rows
                    .GroupBy(
                        policy => policy.PolicyCode,
                        StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .OrderBy(policy =>
                        policy.PriorityLevel)
                    .ThenBy(
                        policy => policy.PolicyCode,
                        StringComparer.OrdinalIgnoreCase)
                    .ToArray();

                if (selected.Length == 0)
                    return selected;

                const string channelSql = """
                    SELECT
                        pc.policyid AS PolicyId,
                        pc.channelcode AS ChannelCode,
                        COALESCE(
                            dc.channelname,
                            pc.channelcode) AS ChannelName,
                        COALESCE(
                            cp.providercode,
                            '') AS ProviderCode,
                        pc.isrequired AS IsRequired
                    FROM executionnotificationpolicychannel pc
                    INNER JOIN
                        notificationdeliverychannels dc
                        ON dc.channelcode =
                           pc.channelcode
                       AND LOWER(
                            COALESCE(dc.status, ''))
                           = 'active'
                    LEFT JOIN
                        executionnotificationchannelprovider cp
                        ON cp.channelcode =
                           pc.channelcode
                       AND cp.isactive = 1
                    WHERE pc.policyid IN @PolicyIds
                      AND pc.isactive = 1
                    ORDER BY
                        pc.policyid,
                        pc.channelcode;
                    """;

                var channelRows =
                    await connection.QueryAsync<
                        PolicyChannelRow>(
                            new CommandDefinition(
                                channelSql,
                                new
                                {
                                    PolicyIds = selected
                                        .Select(item =>
                                            item.PolicyId)
                                        .ToArray()
                                },
                                transaction,
                                cancellationToken:
                                    token));

                var channelMap = channelRows
                    .GroupBy(row => row.PolicyId)
                    .ToDictionary(
                        group => group.Key,
                        group =>
                            (IReadOnlyList<
                                ExecutionNotificationPolicyChannel>)
                            group
                                .Select(row =>
                                    new
                                    ExecutionNotificationPolicyChannel
                                    {
                                        ChannelCode =
                                            row.ChannelCode,
                                        ChannelName =
                                            row.ChannelName,
                                        ProviderCode =
                                            row.ProviderCode,
                                        IsRequired =
                                            row.IsRequired
                                    })
                                .ToArray());

                return selected
                    .Select(policy => policy with
                    {
                        Channels =
                            channelMap.TryGetValue(
                                policy.PolicyId,
                                out var channels)
                                ? channels
                                : Array.Empty<
                                    ExecutionNotificationPolicyChannel>()
                    })
                    .ToArray();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    public Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetTaskAssignedResourcesAsync(
            string databaseCode,
            string projectCode,
            int taskId,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        if (taskId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(taskId));
        }

        const string sql = """
            SELECT DISTINCT
                TRIM(r.contactid) AS ResourceId,
                COALESCE(
                    NULLIF(TRIM(r.resourcename), ''),
                    CONCAT(
                        'Resource ',
                        r.resourceid))
                    AS ResourceName,
                COALESCE(r.contactemail, '')
                    AS Email,
                COALESCE(r.phoneno, '')
                    AS PhoneNo,
                CAST(a.ProjectCode AS CHAR)
                    AS ProjectCode
            FROM assignments a
            INNER JOIN resources r
                ON r.resourceid = a.ResourceId
            WHERE CAST(a.ProjectCode AS CHAR)
                    = @ProjectCode
              AND a.TaskId = @TaskId
              AND COALESCE(a.isactive, 1) = 1
              AND LOWER(
                    COALESCE(
                        a.allocationstatus,
                        'active'))
                    = 'active'
              AND NULLIF(TRIM(r.contactid), '') IS NOT NULL
            ORDER BY ResourceName;
            """;

        return QueryRecipientsAsync(
            databaseCode,
            sql,
            new
            {
                ProjectCode = projectCode.Trim(),
                TaskId = taskId
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetProjectResourcesAsync(
            string databaseCode,
            string projectCode,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        const string sql = """
            SELECT DISTINCT
                TRIM(r.contactid) AS ResourceId,
                COALESCE(
                    NULLIF(TRIM(r.resourcename), ''),
                    CONCAT(
                        'Resource ',
                        r.resourceid))
                    AS ResourceName,
                COALESCE(r.contactemail, '')
                    AS Email,
                COALESCE(r.phoneno, '')
                    AS PhoneNo,
                COALESCE(r.projectcode, '')
                    AS ProjectCode
            FROM resources r
            WHERE NULLIF(TRIM(r.contactid), '') IS NOT NULL
              AND CAST(r.projectcode AS CHAR)
                    = @ProjectCode
            ORDER BY ResourceName;
            """;

        return QueryRecipientsAsync(
            databaseCode,
            sql,
            new
            {
                ProjectCode = projectCode.Trim()
            },
            cancellationToken);
    }

    public Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetWorkflowRoleResourcesAsync(
            string databaseCode,
            string roleCode,
            string? appCode,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(roleCode);

        const string sql = """
            SELECT DISTINCT
                TRIM(u.userid) AS ResourceId,
                COALESCE(
                    NULLIF(TRIM(r.resourcename), ''),
                    NULLIF(TRIM(u.fullname), ''),
                    u.username,
                    u.userid)
                    AS ResourceName,
                COALESCE(
                    NULLIF(
                        TRIM(CONVERT(r.contactemail USING utf8mb4)),
                        _utf8mb4''
                    ),
                    CONVERT(u.email USING utf8mb4),
                    _utf8mb4''
                ) COLLATE utf8mb4_uca1400_ai_ci
                    AS Email,
                COALESCE(
                    NULLIF(
                        TRIM(CONVERT(r.phoneno USING utf8mb4)),
                        _utf8mb4''
                    ),
                    CONVERT(u.tel USING utf8mb4),
                    _utf8mb4''
                ) COLLATE utf8mb4_uca1400_ai_ci
                    AS PhoneNo,
                COALESCE(r.projectcode, '')
                    AS ProjectCode
            FROM users u
            LEFT JOIN resources r
                ON BINARY TRIM(r.contactid) =
                   BINARY TRIM(u.userid)
            WHERE u.isactive = 1
              AND u.workflowrolecode = @RoleCode
              AND
              (
                  @AppCode = ''
                  OR u.appcode = @AppCode
              )
              AND u.userid IS NOT NULL
              AND TRIM(u.userid) <> ''
            ORDER BY ResourceName;
            """;

        return QueryRecipientsAsync(
            databaseCode,
            sql,
            new
            {
                RoleCode = roleCode.Trim(),
                AppCode = appCode?.Trim()
                    ?? string.Empty
            },
            cancellationToken);
    }

    public Task<ExecutionNotificationRecipient?>
        GetResourceByIdAsync(
            string databaseCode,
            string resourceId,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(resourceId);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        TRIM(r.contactid) AS ResourceId,
                        COALESCE(
                            NULLIF(TRIM(r.resourcename), ''),
                            CONCAT('Resource ', r.resourceid))
                            AS ResourceName,
                        COALESCE(r.contactemail, '')
                            AS Email,
                        COALESCE(r.phoneno, '')
                            AS PhoneNo,
                        COALESCE(r.projectcode, '')
                            AS ProjectCode
                    FROM resources r
                    WHERE r.resourceid = @ResourceId
                      AND NULLIF(TRIM(r.contactid), '') IS NOT NULL
                    ORDER BY r.autonumber DESC
                    LIMIT 1;
                    """;

                return await connection
                    .QueryFirstOrDefaultAsync<
                        ExecutionNotificationRecipient>(
                            new CommandDefinition(
                                sql,
                                new
                                {
                                    ResourceId = resourceId.Trim()
                                },
                                transaction,
                                cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }


    public Task<ExecutionNotificationRecipient?>
        GetResourceForUserAsync(
            string databaseCode,
            string userId,
            string? projectCode = null,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string sql = """
                SELECT
                    COALESCE(
                        NULLIF(
                            TRIM(
                                CONVERT(
                                    u.userid USING utf8mb4
                                )
                            ),
                            _utf8mb4''
                        ),
                        CAST(
                            r.resourceid
                            AS CHAR CHARACTER SET utf8mb4
                        )
                    ) COLLATE utf8mb4_uca1400_ai_ci
                        AS ResourceId,

                    COALESCE(
                        NULLIF(
                            TRIM(
                                CONVERT(
                                    r.resourcename USING utf8mb4
                                )
                            ),
                            _utf8mb4''
                        ),
                        NULLIF(
                            TRIM(
                                CONVERT(
                                    u.fullname USING utf8mb4
                                )
                            ),
                            _utf8mb4''
                        ),
                        CONVERT(
                            u.username USING utf8mb4
                        ),
                        CONVERT(
                            u.userid USING utf8mb4
                        )
                    ) COLLATE utf8mb4_uca1400_ai_ci
                        AS ResourceName,

                    COALESCE(
                        NULLIF(
                            TRIM(
                                CONVERT(
                                    r.contactemail USING utf8mb4
                                )
                            ),
                            _utf8mb4''
                        ),
                        CONVERT(
                            u.email USING utf8mb4
                        ),
                        _utf8mb4''
                    ) COLLATE utf8mb4_uca1400_ai_ci
                        AS Email,

                    COALESCE(
                        NULLIF(
                            TRIM(
                                CONVERT(
                                    r.phoneno USING utf8mb4
                                )
                            ),
                            _utf8mb4''
                        ),
                        CONVERT(
                            u.tel USING utf8mb4
                        ),
                        _utf8mb4''
                    ) COLLATE utf8mb4_uca1400_ai_ci
                        AS PhoneNo,

                    COALESCE(
                        CONVERT(
                            r.projectcode USING utf8mb4
                        ),
                        _utf8mb4''
                    ) COLLATE utf8mb4_uca1400_ai_ci
                        AS ProjectCode

                FROM users u

                LEFT JOIN resources r
                    ON
                    (
                        BINARY TRIM(
                            CONVERT(
                                r.contactid USING utf8mb4
                            )
                        )
                        =
                        BINARY TRIM(
                            CONVERT(
                                u.userid USING utf8mb4
                            )
                        )
                    )

                WHERE
                    CONVERT(
                        u.userid USING utf8mb4
                    ) COLLATE utf8mb4_uca1400_ai_ci
                    =
                    CONVERT(
                        @UserId USING utf8mb4
                    ) COLLATE utf8mb4_uca1400_ai_ci

                ORDER BY
                    CASE
                        WHEN
                            CONVERT(
                                @ProjectCode USING utf8mb4
                            ) COLLATE utf8mb4_uca1400_ai_ci
                            <> _utf8mb4''
                        AND
                            CONVERT(
                                r.projectcode USING utf8mb4
                            ) COLLATE utf8mb4_uca1400_ai_ci
                            =
                            CONVERT(
                                @ProjectCode USING utf8mb4
                            ) COLLATE utf8mb4_uca1400_ai_ci
                        THEN 0

                        WHEN
                            r.projectcode IS NULL
                            OR
                            TRIM(
                                CONVERT(
                                    r.projectcode USING utf8mb4
                                )
                            ) = _utf8mb4''
                        THEN 1

                        ELSE 2
                    END,
                    u.id DESC,
                    r.autonumber DESC

                LIMIT 1;
                """;

                return await connection
                    .QueryFirstOrDefaultAsync<
                        ExecutionNotificationRecipient>(
                        new CommandDefinition(
                            sql,
                            new
                            {
                                UserId = userId.Trim(),
                                ProjectCode =
                                    projectCode?.Trim()
                                    ?? string.Empty
                            },
                            transaction,
                            cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }


    public Task<string?> GetReopenRequesterUserIdAsync(
        string databaseCode,
        string requestNo,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(requestNo);

        return QueryScalarAsync<string?>(
            databaseCode,
            """
            SELECT requestedbyuserid
            FROM taskreopenrequest
            WHERE requestno = @RequestNo
            LIMIT 1;
            """,
            new
            {
                RequestNo = requestNo.Trim()
            },
            cancellationToken);
    }

    public Task<string?>
        GetVerificationSubmitterUserIdAsync(
            string databaseCode,
            string projectCode,
            int taskId,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        if (taskId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(taskId));
        }

        return QueryScalarAsync<string?>(
            databaseCode,
            """
            SELECT performedbyuserid
            FROM taskexecutionhistory
            WHERE projectcode = @ProjectCode
              AND taskid = @TaskId
              AND commandcode =
                  'SubmitTaskForVerification'
            ORDER BY
                performedatutc DESC,
                eventid DESC
            LIMIT 1;
            """,
            new
            {
                ProjectCode = projectCode.Trim(),
                TaskId = taskId.ToString()
            },
            cancellationToken);
    }

    public Task<bool> UserCanAccessProjectAsync(
        string databaseCode,
        string userId,
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        return QueryScalarAsync<bool>(
            databaseCode,
            """
            SELECT CASE
                WHEN EXISTS
                (
                    SELECT 1
                    FROM users u
                    LEFT JOIN resources r
                        ON BINARY TRIM(r.contactid) =
                           BINARY TRIM(u.userid)
                    WHERE u.userid = @UserId
                      AND u.isactive = 1
                      AND
                      (
                          COALESCE(
                              u.accessall,
                              0) = 1

                          OR CAST(
                              r.projectcode AS CHAR)
                              = @ProjectCode

                          OR EXISTS
                          (
                              SELECT 1
                              FROM assignments a
                              WHERE a.ResourceId =
                                  r.resourceid
                                AND CAST(
                                    a.ProjectCode
                                    AS CHAR)
                                    = @ProjectCode
                                AND COALESCE(
                                    a.isactive,
                                    1) = 1
                                AND LOWER(
                                    COALESCE(
                                        a.allocationstatus,
                                        'active'))
                                    = 'active'
                          )
                      )
                )
                THEN 1
                ELSE 0
            END;
            """,
            new
            {
                UserId = userId.Trim(),
                ProjectCode = projectCode.Trim()
            },
            cancellationToken);
    }

    public Task<string?> GetUserWorkflowRoleAsync(
        string databaseCode,
        string userId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(userId);

        return QueryScalarAsync<string?>(
            databaseCode,
            """
            SELECT workflowrolecode
            FROM users
            WHERE userid = @UserId
              AND isactive = 1
            ORDER BY id DESC
            LIMIT 1;
            """,
            new
            {
                UserId = userId.Trim()
            },
            cancellationToken);
    }

    private Task<IReadOnlyList<
        ExecutionNotificationRecipient>>
        QueryRecipientsAsync(
            string databaseCode,
            string sql,
            object parameters,
            CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync<
            IReadOnlyList<ExecutionNotificationRecipient>>(
            async (connection, transaction, token) =>
            {
                var rows =
                    await connection.QueryAsync<
                        ExecutionNotificationRecipient>(
                            new CommandDefinition(
                                sql,
                                parameters,
                                transaction,
                                cancellationToken:
                                    token));

                return rows
                    .Where(row =>
                        !string.IsNullOrWhiteSpace(
                            row.ResourceId))
                    .GroupBy(
                        row => row.ResourceId,
                        StringComparer.OrdinalIgnoreCase)
                    .Select(group => group.First())
                    .ToArray();
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private Task<T> QueryScalarAsync<T>(
        string databaseCode,
        string sql,
        object parameters,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            (connection, transaction, token) =>
                connection.ExecuteScalarAsync<T>(
                    new CommandDefinition(
                        sql,
                        parameters,
                        transaction,
                        cancellationToken: token)),
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private Task ExecuteAsync(
        string databaseCode,
        string sql,
        object parameters,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                await connection.ExecuteAsync(
                    new CommandDefinition(
                        sql,
                        parameters,
                        transaction,
                        cancellationToken: token));
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private Task ExecuteRequiredAsync(
        string databaseCode,
        string sql,
        object parameters,
        string failureMessage,
        CancellationToken cancellationToken)
    {
        return _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                var affected =
                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            sql,
                            parameters,
                            transaction,
                            cancellationToken: token));

                if (affected != 1)
                    throw new InvalidOperationException(
                        failureMessage);
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private static string NormalizeCompany(
        string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? "*"
            : value.Trim();
    }

    private static string? EmptyToNull(
        string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();
    }

    private static string Limit(
        string? value,
        int max)
    {
        var normalized = value?.Trim()
            ?? string.Empty;

        return normalized.Length <= max
            ? normalized
            : normalized[..max];
    }

    private static DateTime EnsureUtc(
        DateTime value) => value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local =>
                value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(
                value,
                DateTimeKind.Utc)
        };

    private static bool IsEnabled(
        string? value)
    {
        return string.Equals(
                   value,
                   "1",
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   value,
                   "true",
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   value,
                   "yes",
                   StringComparison.OrdinalIgnoreCase);
    }

    private static ExecutionIntegrationValidationIssue
        Issue(
            string databaseCode,
            string code,
            string message)
    {
        return new ExecutionIntegrationValidationIssue
        {
            DatabaseCode = databaseCode,
            Code = code,
            Message = message
        };
    }

    private static string ExtractLifecycleReason(
        string? metadataJson)
    {
        if (string.IsNullOrWhiteSpace(metadataJson))
            return string.Empty;

        try
        {
            using var document =
                JsonDocument.Parse(metadataJson);

            if (document.RootElement.ValueKind !=
                JsonValueKind.Object)
            {
                return string.Empty;
            }

            foreach (var property in
                     document.RootElement.EnumerateObject())
            {
                if (property.NameEquals("ReasonCode") ||
                    property.NameEquals("ImpactStatement"))
                {
                    var value = property.Value
                        .ToString()
                        .Trim();

                    if (!string.IsNullOrWhiteSpace(value))
                        return value;
                }
            }
        }
        catch (JsonException)
        {
            // The outbox event remains usable even when optional
            // historical metadata is malformed.
        }

        return string.Empty;
    }

    private static string FirstNonEmpty(
        params string?[] values)
    {
        return values
            .FirstOrDefault(value =>
                !string.IsNullOrWhiteSpace(value))
            ?.Trim()
            ?? string.Empty;
    }

    private sealed class ExecutionHistoryContextRow
    {
        public string Comment { get; init; }
            = string.Empty;

        public string MetadataJson { get; init; }
            = string.Empty;
    }

    private sealed class ReopenContextRow
    {
        public string WorkflowCode { get; init; }
            = string.Empty;

        public string CurrentRoleCode { get; init; }
            = string.Empty;

        public string LastDecisionRoleCode { get; init; }
            = string.Empty;

        public string RequestedByUserId { get; init; }
            = string.Empty;
    }

    private sealed class PolicyChannelRow
    {
        public long PolicyId { get; init; }
        public string ChannelCode { get; init; }
            = string.Empty;
        public string ChannelName { get; init; }
            = string.Empty;
        public string ProviderCode { get; init; }
            = string.Empty;
        public bool IsRequired { get; init; }
    }
}
