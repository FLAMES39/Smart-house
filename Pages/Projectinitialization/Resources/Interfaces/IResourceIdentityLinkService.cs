using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces;

public interface IResourceIdentityLinkService
{
    Task<ResourceIdentityLink?> FindByUserIdAsync(string userId, CancellationToken cancellationToken = default);
    Task<bool> ResourceExistsAsync(int resourceId, CancellationToken cancellationToken = default);
    Task EnsureResourceExistsForUserAsync(ResourceIdentityLink link, CancellationToken cancellationToken = default);
}
