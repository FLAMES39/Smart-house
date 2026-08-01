namespace SmartHouse.Modules.Security.Identity.Claims;

public interface ICurrentUserService
{
    Task<CurrentUserContext> GetCurrentUserAsync(CancellationToken cancellationToken = default);
}