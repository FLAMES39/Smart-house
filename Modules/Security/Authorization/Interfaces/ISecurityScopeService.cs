namespace SmartHouse.Modules.Security.Authorization.Interfaces
{
    public interface ISecurityScopeService
    {
        Task<bool> CurrentUserHasAccessAllAsync(CancellationToken cancellationToken = default);

    }
}
