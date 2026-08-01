namespace SmartHouse.Modules.Dashboard.Dtos
{
    public class ProjectBudgetBreakdownRow
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public string TaskName { get; set; } = string.Empty;
        public string TaskId { get; set; } = string.Empty;
        public string ResourceName { get; set; } = string.Empty;

        public decimal ProjectBudget { get; set; }
        public decimal EstimatedTaskCost { get; set; }
        public decimal BaseTaskCost { get; set; }
        public decimal AdditionalCost { get; set; }
        public decimal ResourceAllocationCost { get; set; }

        public decimal ActualTaskCost => BaseTaskCost + AdditionalCost;
        public decimal TotalActualCost => ActualTaskCost + ResourceAllocationCost;
        public decimal Variance => EstimatedTaskCost - TotalActualCost;

        public double Progress { get; set; }
        public string Status { get; set; } = string.Empty;
    }
}
