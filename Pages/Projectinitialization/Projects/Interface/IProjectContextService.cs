using SmartHouse.Pages.Projectinitialization.Projects.Models;

namespace SmartHouse.Pages.Projectinitialization.Projects.Interface
{
    public interface IProjectContextService
    {
        Task<CurrentProjectContext> GetCurrentProjectAsync(CancellationToken cancellationToken = default);
        Task SetCurrentProjectAsync(string projectId,CancellationToken cancellationToken = default);
        Task ClearCurrentProjectAsync(CancellationToken cancellationToken = default);
        Task<CurrentProjectSummary> GetCurrentProjectSummaryAsync(CancellationToken cancellationToken = default);

    }
}
