using System.ComponentModel.DataAnnotations;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public class TaskModel
    {
        public string Id { get; set; } = string.Empty;

        public string ProjectCode { get; set; } = string.Empty;

        [Required(ErrorMessage = "Task Name is required")]
        public string Name { get; set; } = string.Empty;

        [Required(ErrorMessage = "Task Priority is required")]
        public string Priority { get; set; } = string.Empty;

        [Required(ErrorMessage = "Task Status is required")]
        public string Status { get; set; } = string.Empty;

        public decimal BaselineDuration { get; set; }

        [Required(ErrorMessage = "Please enter the Baseline Start Date.")]
        [Display(Name = "Baseline Start Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? BaselineStartDate { get; set; }

        [Required(ErrorMessage = "Please enter the Baseline End Date.")]
        [Display(Name = "Baseline End Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? BaselineEndDate { get; set; }

        public DateTime? StartDate { get; set; }

        public DateTime? EndDate { get; set; }

        public string Progress { get; set; } = "0";

        public string? Parentid { get; set; }
        public string TaskType { get; set; } = "Non-Fixed";

        public string Predecessor { get; set; } = string.Empty;

        public decimal BaselineCost { get; set; }

        public string Notes { get; set; } = string.Empty;

        public List<TaskModel> Children { get; set; } = new();

    }
}
