using Dapper;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Models;

namespace SmartHouse.Modules.Execution.Integration.Repositories;

public sealed partial class ExecutionIntegrationRepository
{
    public Task<IReadOnlyList<
        ExecutionIntegrationValidationIssue>>
        ValidateConfigurationAsync(
            string databaseCode,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        return _transactions.ExecuteAsync<
            IReadOnlyList<
                ExecutionIntegrationValidationIssue>>(
            async (connection, transaction, token) =>
            {
                var issues =
                    new List<
                        ExecutionIntegrationValidationIssue>();

                const string policySql = """
                    SELECT
                        p.policycode AS PolicyCode,
                        p.eventtype AS EventType,
                        p.recipientstrategycode
                            AS RecipientStrategyCode,
                        p.recipientparameter
                            AS RecipientParameter,
                        p.categorycode
                            AS CategoryCode,
                        p.targetscopecode
                            AS TargetScopeCode,
                        p.createnotification
                            AS CreateNotification,
                        (
                            SELECT COUNT(1)
                            FROM executionnotificationpolicychannel pc_count
                            WHERE pc_count.policyid = p.policyid
                              AND pc_count.isactive = 1
                        ) AS ChannelCount,
                        c.categorycode
                            AS ActiveCategory,
                        s.scopecode
                            AS ActiveScope,
                        s.requiresresource
                            AS RequiresResource
                    FROM executionnotificationpolicy p
                    LEFT JOIN notificationcategories c
                        ON c.categorycode =
                           p.categorycode
                       AND LOWER(
                            COALESCE(c.status, ''))
                           = 'active'
                    LEFT JOIN notificationtargetscopes s
                        ON s.scopecode =
                           p.targetscopecode
                       AND LOWER(
                            COALESCE(s.status, ''))
                           = 'active'
                    WHERE p.isactive = 1;
                    """;

                var policyRows =
                    await connection.QueryAsync<
                        ValidationPolicyRow>(
                            new CommandDefinition(
                                policySql,
                                transaction: transaction,
                                cancellationToken:
                                    token));

                foreach (var row in policyRows)
                {
                    if (!row.CreateNotification)
                        continue;

                    if (row.ChannelCount == 0)
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.CHANNELS",
                            $"Policy '{row.PolicyCode}' has no " +
                            "active channels."));
                    }

                    if (string.IsNullOrWhiteSpace(
                            row.ActiveCategory))
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.CATEGORY",
                            $"Policy " +
                            $"'{row.PolicyCode}' " +
                            "references an inactive or " +
                            $"missing category " +
                            $"'{row.CategoryCode}'."));
                    }

                    if (string.IsNullOrWhiteSpace(
                            row.ActiveScope) ||
                        !IsEnabled(
                            row.RequiresResource))
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.SCOPE",
                            $"Policy " +
                            $"'{row.PolicyCode}' must " +
                            "use an active target scope " +
                            "whose requiresresource flag " +
                            "is enabled."));
                    }

                    if (!ExecutionRecipientStrategyCodes.All
                            .Contains(
                                row.RecipientStrategyCode))
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.STRATEGY",
                            $"Policy '{row.PolicyCode}' uses " +
                            $"unsupported recipient strategy " +
                            $"'{row.RecipientStrategyCode}'."));
                    }

                    if (ExecutionRecipientStrategyCodes
                            .RequiresParameter(
                                row.RecipientStrategyCode) &&
                        (string.IsNullOrWhiteSpace(
                             row.RecipientParameter) ||
                         row.RecipientParameter.StartsWith(
                             "__CONFIGURE",
                             StringComparison
                                 .OrdinalIgnoreCase)))
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.PARAMETER",
                            $"Policy '{row.PolicyCode}' requires " +
                            "a real recipientparameter value."));
                    }
                }

                const string invalidParameterSql = """
                    SELECT
                        p.policycode AS PolicyCode,
                        p.recipientstrategycode
                            AS RecipientStrategyCode,
                        p.recipientparameter
                            AS RecipientParameter
                    FROM executionnotificationpolicy p
                    WHERE p.isactive = 1
                      AND p.createnotification = 1
                      AND
                      (
                          (
                              p.recipientstrategycode =
                                  'WORKFLOW_ROLE'
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM workflowroles wr
                                  WHERE wr.rolecode =
                                        p.recipientparameter
                              )
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM users u
                                  WHERE u.workflowrolecode =
                                        p.recipientparameter
                                    AND u.isactive = 1
                              )
                          )
                          OR
                          (
                              p.recipientstrategycode = 'USER_ID'
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM users u
                                  WHERE u.userid = p.recipientparameter
                                    AND u.isactive = 1
                              )
                          )
                          OR
                          (
                              p.recipientstrategycode = 'RESOURCE_ID'
                              AND NOT EXISTS
                              (
                                  SELECT 1
                                  FROM resources r
                                  WHERE CAST(r.resourceid AS CHAR) =
                                        p.recipientparameter
                              )
                          )
                      );
                    """;

                var parameterRows =
                    await connection.QueryAsync<
                        ValidationParameterRow>(
                            new CommandDefinition(
                                invalidParameterSql,
                                transaction: transaction,
                                cancellationToken: token));

                foreach (var row in parameterRows)
                {
                    issues.Add(Issue(
                        databaseCode,
                        "POLICY.PARAMETER_REFERENCE",
                        $"Policy '{row.PolicyCode}' uses " +
                        $"recipient parameter " +
                        $"'{row.RecipientParameter}' that " +
                        "does not resolve to an active role " +
                        "or user for strategy " +
                        $"'{row.RecipientStrategyCode}'."));
                }

                const string channelSql = """
                    SELECT
                        p.policycode AS PolicyCode,
                        pc.channelcode AS ChannelCode,
                        cp.providercode AS ProviderCode
                    FROM executionnotificationpolicy p
                    INNER JOIN
                        executionnotificationpolicychannel pc
                        ON pc.policyid = p.policyid
                       AND pc.isactive = 1
                    LEFT JOIN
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
                    WHERE p.isactive = 1
                      AND p.createnotification = 1
                      AND
                      (
                          dc.channelcode IS NULL
                          OR cp.providercode IS NULL
                          OR cp.providercode = ''
                      );
                    """;

                var channelRows =
                    await connection.QueryAsync<
                        ValidationChannelRow>(
                            new CommandDefinition(
                                channelSql,
                                transaction: transaction,
                                cancellationToken:
                                    token));

                foreach (var row in channelRows)
                {
                    issues.Add(Issue(
                        databaseCode,
                        "POLICY.CHANNEL",
                        $"Policy '{row.PolicyCode}' " +
                        $"uses channel " +
                        $"'{row.ChannelCode}' without " +
                        "an active delivery-channel/" +
                        "provider mapping."));
                }

                const string unsupportedProviderSql = """
                    SELECT
                        p.policycode AS PolicyCode,
                        pc.channelcode AS ChannelCode,
                        cp.providercode AS ProviderCode
                    FROM executionnotificationpolicy p
                    INNER JOIN executionnotificationpolicychannel pc
                        ON pc.policyid = p.policyid
                       AND pc.isactive = 1
                    INNER JOIN executionnotificationchannelprovider cp
                        ON cp.channelcode = pc.channelcode
                       AND cp.isactive = 1
                    WHERE p.isactive = 1
                      AND p.createnotification = 1
                      AND UPPER(cp.providercode)
                          NOT IN ('SYSTEM', 'EMAIL', 'SMS');
                    """;

                var unsupportedProviders =
                    await connection.QueryAsync<
                        ValidationChannelRow>(
                            new CommandDefinition(
                                unsupportedProviderSql,
                                transaction: transaction,
                                cancellationToken: token));

                foreach (var row in unsupportedProviders)
                {
                    issues.Add(Issue(
                        databaseCode,
                        "POLICY.PROVIDER",
                        $"Policy '{row.PolicyCode}' maps " +
                        $"channel '{row.ChannelCode}' to " +
                        $"unsupported provider " +
                        $"'{row.ProviderCode}'."));
                }

                foreach (var eventType in
                         ExecutionEventCatalog.KnownEventTypes)
                {
                    const string countSql = """
                        SELECT COUNT(1)
                        FROM executionnotificationpolicy
                        WHERE eventtype = @EventType
                          AND companycode = '*'
                          AND isactive = 1;
                        """;

                    var count =
                        await connection
                            .ExecuteScalarAsync<int>(
                                new CommandDefinition(
                                    countSql,
                                    new
                                    {
                                        EventType =
                                            eventType
                                    },
                                    transaction,
                                    cancellationToken:
                                        token));

                    if (count == 0)
                    {
                        issues.Add(Issue(
                            databaseCode,
                            "POLICY.COVERAGE",
                            "No active database-local fallback " +
                            "policy (companycode='*'), including an " +
                            "explicit no-notification policy, exists " +
                            $"for event '{eventType}'."));
                    }
                }

                return issues;
            },
            connectionName: databaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private sealed class ValidationPolicyRow
    {
        public string PolicyCode { get; init; }
            = string.Empty;

        public string EventType { get; init; }
            = string.Empty;

        public string RecipientStrategyCode { get; init; }
            = string.Empty;

        public string? RecipientParameter { get; init; }

        public string? CategoryCode { get; init; }

        public string? TargetScopeCode { get; init; }

        public bool CreateNotification { get; init; }

        public int ChannelCount { get; init; }

        public string? ActiveCategory { get; init; }

        public string? ActiveScope { get; init; }

        public string? RequiresResource { get; init; }
    }

    private sealed class ValidationParameterRow
    {
        public string PolicyCode { get; init; }
            = string.Empty;

        public string RecipientStrategyCode { get; init; }
            = string.Empty;

        public string? RecipientParameter { get; init; }
    }

    private sealed class ValidationChannelRow
    {
        public string PolicyCode { get; init; }
            = string.Empty;

        public string ChannelCode { get; init; }
            = string.Empty;

        public string? ProviderCode { get; init; }
    }
}
