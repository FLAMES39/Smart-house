using SmartHouse.Modules.Security.Authorization.Interfaces;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;

namespace SmartHouse.Modules.Security.Authorization.Services
{
    public sealed class SecurityScopeService : ISecurityScopeService
    {
        private readonly IDapperExecutor _db;
        private readonly ICurrentUserService _currentUserService;
        private readonly ILogger<SecurityScopeService> _logger;

        public SecurityScopeService(
            IDapperExecutor db,
            ICurrentUserService currentUserService,
            ILogger<SecurityScopeService> logger)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<bool> CurrentUserHasAccessAllAsync(CancellationToken cancellationToken = default)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                return false;

            const string sql = """
            SELECT COALESCE(accessall, 0)
            FROM users
            WHERE userid = @UserId
            LIMIT 1;
            """;

            var accessAll = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new
                {
                    UserId = currentUser.UserId
                },
                cancellationToken: cancellationToken);

            var hasAccessAll = accessAll == 1;

            _logger.LogDebug(
                "AccessAll resolved. UserId: {UserId}, AccessAll: {AccessAll}",
                currentUser.UserId,
                hasAccessAll);

            return hasAccessAll;
        }
    }
}
