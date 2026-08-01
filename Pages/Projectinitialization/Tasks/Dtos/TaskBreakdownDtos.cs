using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Dtos
{
    public class TaskBreakdownDtos
    {
        public sealed class MyAssignedTaskItem
        {
            public string TaskId { get; set; } = string.Empty;
            public string ProjectCode { get; set; } = string.Empty;
            public string TaskName { get; set; } = string.Empty;
            public string ParentTaskId { get; set; } = string.Empty;
            public string ParentTaskName { get; set; } = string.Empty;
            public string Predecessor { get; set; } = string.Empty;
            public DateTime? BaselineStartDate { get; set; }
            public DateTime? BaselineEndDate { get; set; }
            public decimal BaselineDuration { get; set; }
            public decimal BaselineCost { get; set; }
            public string Status { get; set; } = string.Empty;
            public string Priority { get; set; } = string.Empty;
            public decimal Progress { get; set; }
            public decimal AssignedUnits { get; set; }
            public int ResourceId { get; set; }
            public string ResourceName { get; set; } = string.Empty;
            public bool CanBreakDown => !string.Equals(Status, "Completed", StringComparison.OrdinalIgnoreCase);
        }

        public sealed class TaskBreakdownRequestItemInput
        {
            [Required(ErrorMessage = "Task name is required.")]
            public string TaskName { get; set; } = string.Empty;

            public string Predecessor { get; set; } = string.Empty;

            [Required(ErrorMessage = "Baseline start date is required.")]
            public DateTime? BaselineStartDate { get; set; }

            [Required(ErrorMessage = "Baseline end date is required.")]
            public DateTime? BaselineEndDate { get; set; }

            public decimal BaselineDuration { get; set; }

            [Range(0, double.MaxValue, ErrorMessage = "Baseline cost cannot be negative.")]
            public decimal BaselineCost { get; set; }

            [Required(ErrorMessage = "Priority is required.")]
            public string Priority { get; set; } = "Medium";

            public string Notes { get; set; } = string.Empty;

            public string TaskType { get; set; } = "Non-Fixed";
        }

        public sealed class SubmitTaskBreakdownRequestInput
        {
            [Required]
            public string ParentTaskId { get; set; } = string.Empty;

            [Required]
            public string Reason { get; set; } = string.Empty;

            public string Remarks { get; set; } = string.Empty;

            public List<TaskBreakdownRequestItemInput> Items { get; set; } = new();
        }

        public sealed class TaskBreakdownRequestListItem
        {
            public string RequestNo { get; set; } = string.Empty;
            public string ProjectCode { get; set; } = string.Empty;
            public string ParentTaskId { get; set; } = string.Empty;
            public string ParentTaskName { get; set; } = string.Empty;
            public string RequestedByUserId { get; set; } = string.Empty;
            public string RequestedByName { get; set; } = string.Empty;
            public int? RequestedByResourceId { get; set; }
            public string WorkflowCode { get; set; } = string.Empty;
            public string Status { get; set; } = string.Empty;
            public string CurrentRoleCode { get; set; } = string.Empty;
            public DateTime? RequestedAtUtc { get; set; }
            public string Reason { get; set; } = string.Empty;
            public string Remarks { get; set; } = string.Empty;
            public int ItemCount { get; set; }
            public bool CanApproveCurrentUser { get; set; }

            public bool IsPending =>
                string.Equals(Status, "Pending", StringComparison.OrdinalIgnoreCase);
        }

        public sealed class TaskBreakdownRequestReview
        {
            public TaskBreakdownRequestListItem Header { get; set; } = new();
            public List<TaskBreakdownRequestItemReview> Items { get; set; } = new();
            public List<TaskBreakdownTrailItem> Trail { get; set; } = new();
        }

        public sealed class TaskBreakdownRequestItemReview
        {
            public int ItemNo { get; set; }
            public string TaskName { get; set; } = string.Empty;
            public string ParentTaskId { get; set; } = string.Empty;
            public string Predecessor { get; set; } = string.Empty;
            public DateTime? BaselineStartDate { get; set; }
            public DateTime? BaselineEndDate { get; set; }
            public decimal BaselineDuration { get; set; }
            public decimal BaselineCost { get; set; }
            public string Priority { get; set; } = string.Empty;
            public string Notes { get; set; } = string.Empty;
            public string TaskType { get; set; } = string.Empty;
            public string CreatedTaskId { get; set; } = string.Empty;
        }

        public sealed class TaskBreakdownTrailItem
        {
            public string Action { get; set; } = string.Empty;
            public string Comment { get; set; } = string.Empty;
            public DateTime? ActionTime { get; set; }
            public int Level { get; set; }
            public string RoleName { get; set; } = string.Empty;
            public string RoleCode { get; set; } = string.Empty;
        }

        public sealed class TaskBreakdownDecisionInput
        {
            public string RequestNo { get; set; } = string.Empty;
            public string Comment { get; set; } = string.Empty;
        }

        public sealed class TaskBreakdownWorkflowDefinition
        {
            public string WorkflowCode { get; set; } = string.Empty;
            public string Level1Role { get; set; } = string.Empty;
            public string Level2Role { get; set; } = string.Empty;
            public string Level3Role { get; set; } = string.Empty;
            public string Level4Role { get; set; } = string.Empty;
            public string Level5Role { get; set; } = string.Empty;

            public IReadOnlyList<string> Roles =>
                new[] { Level1Role, Level2Role, Level3Role, Level4Role, Level5Role }
                    .Where(x => !string.IsNullOrWhiteSpace(x))
                    .Select(x => x.Trim())
                    .ToList();
        }
    }
}
