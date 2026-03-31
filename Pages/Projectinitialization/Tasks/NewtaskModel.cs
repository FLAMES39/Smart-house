using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public class NewtaskModel
    {
        [Required(ErrorMessage = "Please enter Task ID.")]
        [Display(Name = "Task ID")]
        public string ID { get; set; }

        [Required(ErrorMessage = "Please enter Task name.")]
        [Display(Name = "Task Name")]
        public string Name { get; set; }

 
        [Display(Name = "Parent Task")]
        public string ParentID { get; set; }

		[Required(ErrorMessage = "Please enter the Baseline start date.")]
		[Display(Name = "Baseline Start Date")]
		[DataType(DataType.Date)]
		[DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
		public DateTime? BaselineStartDate { get; set; }

		[Required(ErrorMessage = "Please enter the Baseline end date.")]
		[Display(Name = "Baseline End Date")]
		[DataType(DataType.Date)]
		[DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
		public DateTime? BaselineEndDate { get; set; }

		[Required(ErrorMessage = "Please enter Baseline Work Hours.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter a valid Work Hours.")]
        [Display(Name = "Baseline Work Hours")]

        public double BaselineWorkHrs { get; set; }

        [Required(ErrorMessage = "Please enter Baseline Duration.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter Baseline Duration.")]
        [Display(Name = "Baseline Duration")]
        public double BaselineDuration { get; set; }

        [Required(ErrorMessage = "Please enter Baseline Cost.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter Baseline Cost.")]
        [Display(Name = "Baseline Cost")]
        public double BaselineCost { get; set; }

        [Display(Name = "Task predecessor")]
        public string predecessor { get; set; }


        [Required(ErrorMessage = "Please Select Priority.")]
        [Display(Name = "Task Priority")]
        public string Priority { get; set; }

        [Required(ErrorMessage = "Please enter Notes.")]
        [Display(Name = "Notes")]
        public string Notes { get; set; }

        [Required(ErrorMessage = "Please enter Status")]
        [Display(Name = "Status")]
        public String Status { get; set; }
		public String Tasktype { get; set; }
		public String projectcode { get; set; }
	}
}