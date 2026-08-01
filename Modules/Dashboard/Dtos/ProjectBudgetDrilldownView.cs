namespace SmartHouse.Modules.Dashboard.Dtos
{
    public class ProjectBudgetDrilldownView
    {
        public decimal TotalBudget { get; set; }
        public decimal EstimatedCost { get; set; }
        public decimal ActualCost { get; set; }
        public decimal RemainingBudget => TotalBudget - ActualCost;
        public double UtilizationPercent => TotalBudget <= 0 ? 0 : (double)(ActualCost / TotalBudget * 100);
        public byte[] WorkbookBytes { get; set; } = Array.Empty<byte>();
        public List<ProjectBudgetBreakdownRow> Rows { get; set; } = new();
        public List<ProjectDashboardChartPoint> CostByTask { get; set; } = new();
        public List<ProjectDashboardChartPoint> CostSummary { get; set; } = new();
    }
}
