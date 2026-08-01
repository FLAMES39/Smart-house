using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;

namespace SmartHouse.Modules.Security.Database.Service;

public  class UserDatabaseResolver : IUserDatabaseResolver
{
    private readonly ICurrentUserService _currentUserService;

    public UserDatabaseResolver(ICurrentUserService currentUserService)
    {
        _currentUserService = currentUserService;
    }

    public async Task<string> ResolveCurrentDatabaseCodeAsync(CancellationToken cancellationToken = default)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated)
            throw new UnauthorizedAccessException("The current user is not authenticated.");

        if (string.IsNullOrWhiteSpace(currentUser.DatabaseCode))
            throw new InvalidOperationException("The authenticated user does not have a database code claim.");

        return currentUser.DatabaseCode;
    }
}