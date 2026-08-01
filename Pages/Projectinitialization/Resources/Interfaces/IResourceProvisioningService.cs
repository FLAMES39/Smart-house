using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IResourceProvisioningService
    {
        Task<ResourceProvisioningResult> ProvisionResourceAsync(ResourceDetails resource,CancellationToken cancellationToken = default);
        //Task ProvisionResourceAsync(ResourceDetails resource,CancellationToken cancellationToken = default);
    }
}
