using SmartHouse.Modules.Dashboard.Dtos;

namespace SmartHouse.Modules.Dashboard.Interface
{
    public interface IProjectDashboardService
    {
        Task<ProjectDashboardView> GetDashboardAsync(string? projectCode = null,CancellationToken cancellationToken = default);
        Task<ProjectBudgetDrilldownView> GetProjectBudgetDrilldownAsync(string? projectCode = null,CancellationToken cancellationToken = default);
        Task<ProjectDashboardView> GetResourceDashboardAsync(CancellationToken cancellationToken = default);
    }
}
