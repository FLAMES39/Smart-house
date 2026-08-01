using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;

namespace SmartHouse.Modules.Security.Authorization.Rights.Services;

public sealed class OnlineUserActionRightsService : IOnlineUserActionRightsService
{
    private readonly IDapperExecutor _db;
    private readonly ILogger<OnlineUserActionRightsService> _logger;

    public OnlineUserActionRightsService(
        IDapperExecutor db,
        ILogger<OnlineUserActionRightsService> logger)
    {
        _db = db;
        _logger = logger;
    }

    public async Task<bool> HasPermissionAsync(
        string userId,
        string rightCode,
        UserAccessRight action,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId) || string.IsNullOrWhiteSpace(rightCode))
            return false;

        var rights = await GetRightsByUserIdAsync(userId, cancellationToken);

        var right = rights.FirstOrDefault(x =>
            string.Equals(x.RightCode, rightCode, StringComparison.OrdinalIgnoreCase));

        if (right is null)
        {
            _logger.LogInformation(
                "Right not found for user. UserId: {UserId}, RightCode: {RightCode}, Action: {Action}",
                userId,
                rightCode,
                action);

            return false;
        }

        return action switch
        {
            UserAccessRight.View => right.Views == 1,
            UserAccessRight.Edit => right.Edits == 1,
            UserAccessRight.Create => right.Creates == 1,
            UserAccessRight.Delete => right.Deletes == 1,
            UserAccessRight.Approve => right.Approves == 1,
            _ => false
        };
    }

    public async Task<string> GetGroupCodeByUserIdAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return string.Empty;

        const string sql = """
            SELECT groupcode
            FROM users
            WHERE userid = @UserId
            ORDER BY id DESC
            LIMIT 1;
            """;

        var groupCode = await _db.QueryFirstOrDefaultAsync<string>(
            sql,
            new { UserId = userId.Trim() },
            cancellationToken: cancellationToken);

        return groupCode?.Trim() ?? string.Empty;
    }

    public async Task<IReadOnlyList<OnlineUserActionRight>> GetRightsByGroupCodeAsync(
        string groupCode,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(groupCode))
            return Array.Empty<OnlineUserActionRight>();

        const string sql = """
            SELECT
                groupcode AS GroupCode,
                rightcode AS RightCode,
                views AS Views,
                edits AS Edits,
                creates AS Creates,
                deletes AS Deletes,
                approves AS Approves,
                batchcode AS BatchCode
            FROM onlineusersactionrights
            WHERE groupcode = @GroupCode;
            """;

        var rows = await _db.QueryAsync<OnlineUserActionRight>(
            sql,
            new { GroupCode = groupCode.Trim() },
            cancellationToken: cancellationToken);

        return rows.ToList();
    }

    public async Task<IReadOnlyList<OnlineUserActionRight>> GetRightsByUserIdAsync(
        string userId,
        CancellationToken cancellationToken = default)
    {
        var groupCode = await GetGroupCodeByUserIdAsync(userId, cancellationToken);

        if (string.IsNullOrWhiteSpace(groupCode))
        {
            _logger.LogWarning("No rights group found for user. UserId: {UserId}", userId);
            return Array.Empty<OnlineUserActionRight>();
        }

        return await GetRightsByGroupCodeAsync(groupCode, cancellationToken);
    }
}