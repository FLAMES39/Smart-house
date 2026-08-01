using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public class NewtaskModel
    {
        [Display(Name = "Task ID")]
        public string ID { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please enter Task name.")]
        [Display(Name = "Task Name")]
        public string Name { get; set; } = string.Empty;

        [Display(Name = "Parent Task")]
        public string ParentID { get; set; } = string.Empty;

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

        [Range(0, double.MaxValue, ErrorMessage = "Please enter valid work hours.")]
        [Display(Name = "Baseline Work Hours")]
        public double BaselineWorkHrs { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "Please enter valid baseline duration.")]
        [Display(Name = "Baseline Duration")]
        public double BaselineDuration { get; set; }

        [Range(0, double.MaxValue, ErrorMessage = "Please enter valid baseline cost.")]
        [Display(Name = "Baseline Cost")]
        public double BaselineCost { get; set; }

        [Display(Name = "Task predecessor")]
        public string predecessor { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please select priority.")]
        [Display(Name = "Task Priority")]
        public string Priority { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please enter notes.")]
        [Display(Name = "Notes")]
        public string Notes { get; set; } = string.Empty;

        [Required(ErrorMessage = "Please select status.")]
        [Display(Name = "Status")]
        public string Status { get; set; } = "Not Started";

        public string Tasktype { get; set; } = "Non-Fixed";

        public string projectcode { get; set; } = string.Empty;
    }
}