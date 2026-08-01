namespace SmartHouse.Pages.Projectinitialization.Projects.Models
{
    public class CurrentProjectSummary
    {
        public string ProjectId { get; set; } = string.Empty;
        public string ProjectName { get; set; } = string.Empty;
        public bool IsAllProjects { get; set; }

        public string Status { get; set; } = string.Empty;
        public decimal Progress { get; set; }

        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }

        public int TotalTasks { get; set; }
        public int CompletedTasks { get; set; }
        public int DelayedTasks { get; set; }
        public int TotalResources { get; set; }

        public decimal ProjectBudget { get; set; }
        public decimal EstimatedCost { get; set; }

        public DateTime? LastSwitchedOn { get; set; }

        public int DaysRemaining
        {
            get
            {
                if (!EndDate.HasValue)
                    return 0;

                var remaining = (EndDate.Value.Date - DateTime.Today).Days;
                return remaining < 0 ? 0 : remaining;
            }
        }

        public string HealthStatus
        {
            get
            {
                if (DelayedTasks > 0)
                    return "At Risk";

                if (EndDate.HasValue && EndDate.Value.Date < DateTime.Today && Progress < 100)
                    return "Delayed";

                if (Progress >= 100)
                    return "Completed";

                return "On Track";
            }
        }
    }
}
