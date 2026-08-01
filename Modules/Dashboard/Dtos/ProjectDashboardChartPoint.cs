namespace SmartHouse.Modules.Dashboard.Dtos
{
    public class ProjectDashboardChartPoint
    {
        public string Label { get; set; } = string.Empty;
        public double Value { get; set; }
        public string? SecondaryLabel { get; set; }
        public string Color { get; set; } = "#7c3aed";

    }
}
