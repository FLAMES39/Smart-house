using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Interfaces
{
    public interface IChildResourceCreationRequestService
    {
        Task<ResourceProvisioningResult> SubmitHumanChildResourceRequestAsync(
     ResourceDetails resource,
     string projectCode,
     int parentUserPk,
     string requestedByUserId,
     CancellationToken cancellationToken = default);
    }
}
