using System.ComponentModel.DataAnnotations;
using SmartHouse.Pages.Projectinitialization.ResourceAllocation;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public class TaskModel
    {
        public string Id { get; set; }
		public string ProjectCode { get; set; }

		[Required(ErrorMessage = "Task Name is required")]
		public string Name { get; set; }

		[Required(ErrorMessage = "Task Priority is required")]
		public string Priority { get; set; }

		[Required(ErrorMessage = "Task Status is required")]
		public string Status { get; set; }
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
		public string Progress { get; set; }
		public string Parentid { get; set; }
		public string TaskType { get; set; }
		public string Predecessor { get; set; }
		public decimal BaselineCost { get; set; }
		// This property holds child tasks
		public List<TaskModel> Children { get; set; } = new List<TaskModel>();
       
    }
}
