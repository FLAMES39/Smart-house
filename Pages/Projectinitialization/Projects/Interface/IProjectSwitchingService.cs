using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Pages.Projectinitialization.Projects.Interface
{
    public interface IProjectSwitchingService
    {
        Task<IReadOnlyList<SwitchableProjectModel>> GetSwitchableProjectsAsync(CancellationToken cancellationToken = default);
        Task<bool> CanCurrentUserSwitchProjectAsync(CancellationToken cancellationToken = default);
    }
}
