using SmartHouse.Pages.Projectinitialization.Resources.Dtos;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceScopeResolver
    {
        Task<ResourceScopeContext> ResolveAsync(CancellationToken cancellationToken = default);
    }
}
