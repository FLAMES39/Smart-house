using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Projects
{
    public class ProjectModel
    {
        [Required(ErrorMessage = "Project Name is required")]
        public string ProjectName { get; set; }
        public string Description { get; set; }
        public string ProjectId { get; set; }
        [Required(ErrorMessage = "Please enter the project start date.")]
        [Display(Name = "Start Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? StartDate { get; set; }
        [Required(ErrorMessage = "Please enter the project End date.")]
        [Display(Name = "End Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? EndDate { get; set; }
        [Required(ErrorMessage = "Project Location required")]
        public string Location { get; set; }
        [Required(ErrorMessage = "Project Status required")]
        public string Status { get; set; }
        public decimal Progress { get; set; }
    }
}

