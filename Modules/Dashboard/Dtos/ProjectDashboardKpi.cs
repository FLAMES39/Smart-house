namespace SmartHouse.Modules.Dashboard.Dtos
{
    public class ProjectDashboardKpi
    {
        public string Title { get; set; } = string.Empty;
        public string Value { get; set; } = "0";
        public string SubText { get; set; } = string.Empty;
        public string TrendText { get; set; } = string.Empty;
        public string IconCss { get; set; } = string.Empty;
        public string ThemeClass { get; set; } = string.Empty;
    }
}
