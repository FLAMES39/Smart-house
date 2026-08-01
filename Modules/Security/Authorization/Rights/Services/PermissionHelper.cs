using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Identity.Claims;

namespace SmartHouse.Modules.Security.Authorization.Rights.Services;
public sealed class PermissionHelper
{
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<PermissionHelper> _logger;

    private IReadOnlyList<OnlineUserActionRight>? _cachedRights;
    private string? _cachedUserId;

    public PermissionHelper(
        IOnlineUserActionRightsService rightsService,
        ICurrentUserService currentUserService,
        ILogger<PermissionHelper> logger)
    {
        _rightsService = rightsService;
        _currentUserService = currentUserService;
        _logger = logger;
    }

    public async Task<bool> HasPermissionAsync(
        string rightCode,
        UserAccessRight action,
        CancellationToken cancellationToken = default)
    {
        try
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync();

            if (!currentUser.IsAuthenticated || string.IsNullOrWhiteSpace(currentUser.UserId))
                return false;

            var rights = await GetCachedRightsAsync(currentUser.UserId, cancellationToken);

            var checker = new PermissionChecker(rights);

            return checker.HasPermission(rightCode, action);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Permission check failed. RightCode: {RightCode}, Action: {Action}",
                rightCode,
                action);

            return false;
        }
    }

    public async Task<IReadOnlyList<OnlineUserActionRight>> GetCachedRightsAsync(string userId,CancellationToken cancellationToken = default)
    {
        if (_cachedRights is not null &&
            string.Equals(_cachedUserId, userId, StringComparison.OrdinalIgnoreCase))
        {
            return _cachedRights;
        }

        _cachedRights = await _rightsService.GetRightsByUserIdAsync(
            userId,
            cancellationToken);

        _cachedUserId = userId;

        return _cachedRights;
    }

    public void ClearCache()
    {
        _cachedUserId = null;
        _cachedRights = null;
    }
}