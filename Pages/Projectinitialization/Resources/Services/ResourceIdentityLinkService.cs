using Dapper;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Database.Transactions;
using SmartHouse.Pages.Projectinitialization.Resources.Interfaces;
using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Services;

public sealed class ResourceIdentityLinkService : IResourceIdentityLinkService
{
    private const int MaximumUserIdLength = 50;

    private readonly IDapperExecutor _db;
    private readonly IDatabaseTransactionRunner _transactions;
    private readonly ILogger<ResourceIdentityLinkService> _logger;

    public ResourceIdentityLinkService(
        IDapperExecutor db,
        IDatabaseTransactionRunner transactions,
        ILogger<ResourceIdentityLinkService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ResourceIdentityLink?> FindByUserIdAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var normalizedUserId = NormalizeUserId(userId);

        const string integritySql = """
            SELECT COUNT(DISTINCT resourceid)
            FROM resources
            WHERE contactid = @UserId
              AND resourceid IS NOT NULL;
            """;

        var distinctResourceIds = await _db.ExecuteScalarAsync<int>(
            integritySql,
            new { UserId = normalizedUserId },
            cancellationToken: cancellationToken);

        if (distinctResourceIds > 1)
        {
            throw new InvalidOperationException(
                $"User '{normalizedUserId}' is linked to multiple resource IDs.");
        }

        const string sql = """
            SELECT resourceid AS ResourceId, contactid AS UserId, resourcename AS ResourceName,
                   contactemail AS Email, phoneno AS Tel, resourcetype AS ResourceType,
                   resourcestatus AS ResourceStatus, resourceavailability AS ResourceAvailability,
                   parentresourceid AS ParentResourceId
            FROM resources
            WHERE contactid = @UserId
              AND resourceid IS NOT NULL
            ORDER BY autonumber
            LIMIT 1;
            """;

        return await _db.QueryFirstOrDefaultAsync<ResourceIdentityLink>(
            sql,
            new { UserId = normalizedUserId },
            cancellationToken: cancellationToken);
    }

    public async Task<bool> ResourceExistsAsync(
        int resourceId,
        CancellationToken cancellationToken = default)
    {
        if (resourceId <= 0)
            throw new ArgumentOutOfRangeException(nameof(resourceId));

        const string sql = """
            SELECT COUNT(1)
            FROM resources
            WHERE resourceid = @ResourceId;
            """;

        var count = await _db.ExecuteScalarAsync<int>(
            sql,
            new { ResourceId = resourceId },
            cancellationToken: cancellationToken);

        return count > 0;
    }

    public async Task EnsureResourceExistsForUserAsync(
        ResourceIdentityLink link,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(link);

        var userId = NormalizeUserId(link.UserId);
        var resourceName = NormalizeRequired(link.ResourceName, nameof(link.ResourceName), 80);
        var email = NormalizeRequired(link.Email, nameof(link.Email), 90);
        var tel = NormalizeRequired(link.Tel, nameof(link.Tel), 80);

        var existing = await FindByUserIdAsync(userId, cancellationToken);
        if (existing is not null)
        {
            if (link.ResourceId > 0 && existing.ResourceId != link.ResourceId)
            {
                throw new InvalidOperationException(
                    $"User '{userId}' is already linked to resource {existing.ResourceId}.");
            }

            return;
        }

        var allocatedResourceId = await _transactions.ExecuteAsync(
            async (connection, transaction, token) =>
            {
                const string existingLinkSql = """
                    SELECT resourceid
                    FROM resources
                    WHERE contactid = @UserId
                      AND resourceid IS NOT NULL
                    ORDER BY autonumber
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var existingResourceId = await connection.QueryFirstOrDefaultAsync<int?>(
                    new CommandDefinition(
                        existingLinkSql,
                        new { UserId = userId },
                        transaction,
                        cancellationToken: token));

                if (existingResourceId.HasValue)
                    return existingResourceId.Value;

                var resourceId = link.ResourceId;

                if (resourceId <= 0)
                {
                    const string allocateSql = """
                        INSERT INTO resourceidsequence (issuedatutc)
                        VALUES (UTC_TIMESTAMP(6));
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            allocateSql,
                            transaction: transaction,
                            cancellationToken: token));

                    resourceId = await connection.ExecuteScalarAsync<int>(
                        new CommandDefinition(
                            "SELECT LAST_INSERT_ID();",
                            transaction: transaction,
                            cancellationToken: token));
                }
                else
                {
                    const string reserveSql = """
                        INSERT IGNORE INTO resourceidsequence (resourceid, issuedatutc)
                        VALUES (@ResourceId, UTC_TIMESTAMP(6));
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            reserveSql,
                            new { ResourceId = resourceId },
                            transaction,
                            cancellationToken: token));
                }

                const string conflictingResourceSql = """
                    SELECT contactid
                    FROM resources
                    WHERE resourceid = @ResourceId
                    LIMIT 1
                    FOR UPDATE;
                    """;

                var conflictingContactId = await connection.QueryFirstOrDefaultAsync<string?>(
                    new CommandDefinition(
                        conflictingResourceSql,
                        new { ResourceId = resourceId },
                        transaction,
                        cancellationToken: token));

                if (!string.IsNullOrWhiteSpace(conflictingContactId) &&
                    !string.Equals(conflictingContactId.Trim(), userId, StringComparison.OrdinalIgnoreCase))
                {
                    throw new InvalidOperationException(
                        $"Resource ID {resourceId} is already linked to user '{conflictingContactId}'.");
                }

                const string insertSql = """
                    INSERT INTO resources
                    (resourceid, parentresourceid, resourcename, resourcedescription, resourcecost,
                     resourcelocation, resourcetype, resourceavailability, resourcestatus, contactname,
                     contactemail, phoneno, contactid, role, company, notes, maxunits, progressstatus)
                    VALUES
                    (@ResourceId, @ParentResourceId, @ResourceName, '', '0', '', @ResourceType,
                     @ResourceAvailability, @ResourceStatus, @ResourceName, @Email, @Tel, @UserId,
                     '', '', '', '1', '0');
                    """;

                var inserted = await connection.ExecuteAsync(
                    new CommandDefinition(
                        insertSql,
                        new
                        {
                            ResourceId = resourceId,
                            link.ParentResourceId,
                            ResourceName = resourceName,
                            Email = email,
                            Tel = tel,
                            UserId = userId,
                            ResourceType = NormalizeOptional(link.ResourceType, "Human", 90),
                            ResourceAvailability = NormalizeOptional(link.ResourceAvailability, "Available", 90),
                            ResourceStatus = NormalizeOptional(link.ResourceStatus, "Active", 90)
                        },
                        transaction,
                        cancellationToken: token));

                if (inserted != 1)
                    throw new InvalidOperationException("The resource identity link could not be created.");

                return resourceId;
            },
            cancellationToken: cancellationToken);

        link.ResourceId = allocatedResourceId;
        link.UserId = userId;

        _logger.LogInformation(
            "Resource identity link created. ResourceId: {ResourceId}, UserId: {UserId}",
            allocatedResourceId,
            userId);
    }

    private static string NormalizeUserId(string value) =>
        NormalizeRequired(value, nameof(value), MaximumUserIdLength);

    private static string NormalizeRequired(string value, string parameterName, int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} cannot be empty.", parameterName);

        var normalized = value.Trim();
        if (normalized.Length > maximumLength)
            throw new ArgumentException($"{parameterName} cannot exceed {maximumLength} characters.", parameterName);

        return normalized;
    }

    private static string NormalizeOptional(string? value, string fallback, int maximumLength)
    {
        var normalized = string.IsNullOrWhiteSpace(value) ? fallback : value.Trim();
        return normalized.Length <= maximumLength ? normalized : normalized[..maximumLength];
    }
}
