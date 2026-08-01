using SmartHouse.Pages.Projectinitialization.Resources.Dtos;

namespace SmartHouse.Modules.Dashboard.Dtos
{
    public class ProjectDashboardView
    {
        public List<ProjectDashboardKpi> Kpis { get; set; } = new();
        public List<ProjectDashboardChartPoint> ProjectHealth { get; set; } = new();
        public List<ProjectDashboardChartPoint> ProjectStatus { get; set; } = new();
        public List<ProjectDashboardChartPoint> TaskStatus { get; set; } = new();
        public List<ResourceWorkloadPoint> ResourceWorkload { get; set; } = new();
        public List<ProjectDashboardChartPoint> CostSummary { get; set; } = new();
        public List<ProjectDashboardChartPoint> UpcomingTasks { get; set; } = new();
        public decimal TotalBudget { get; set; }
        public decimal TotalTaskCost { get; set; }
        public double AverageProgress { get; set; }
        public List<ProjectDashboardChartPoint> CostVariance { get; set; } = new();

    }
}
