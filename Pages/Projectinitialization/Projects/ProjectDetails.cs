using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Projects
{
    public class ProjectDetails
    {
        [Required(ErrorMessage = "Please enter project ID.")]
        [Display(Name = "Project ID")]
        public string ProjectID { get; set; }

        [Required(ErrorMessage = "Please enter project name.")]
        [Display(Name = "Project Name")]
        public string ProjectName { get; set; }

        [Required(ErrorMessage = "Please enter project description.")]
        [Display(Name = "Project Description")]
        public string ProjectDescription { get; set; }

        [Required(ErrorMessage = "Please enter the project start date.")]
        [Display(Name = "Start Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? StartDate { get; set; }

        [Required(ErrorMessage = "Please enter the project end date.")]
        [Display(Name = "End Date")]
        [DataType(DataType.Date)]
        [DisplayFormat(ApplyFormatInEditMode = true, DataFormatString = "{0:dd-MM-yyyy}")]
        public DateTime? EndDate { get; set; }

        [Required(ErrorMessage = "Please enter Contact ID")]
        [Display(Name = "Contact Id")]
        public String ContactId { get; set; }

        [Required(ErrorMessage = "Please enter name.")]
        [Display(Name = "Name")]
        public string Name { get; set; }

        [Required(ErrorMessage = "Please enter email address.")]
        [EmailAddress(ErrorMessage = "Please enter a valid email address.")]
        [Display(Name = "Email ID")]
        public string EmailID { get; set; }

        [Required(ErrorMessage = "Please enter phone number.")]
        public string PhoneNumber { get; set; }

        [Required(ErrorMessage = "Please enter Role")]
        [Display(Name = "Role")]
        public String Role { get; set; }

        [Required(ErrorMessage = "Please enter Company")]
        [Display(Name = "Company")]
        public String Company { get; set; }

        [Required(ErrorMessage = "Please enter Notes")]
        [Display(Name = "Notes")]
        public String Notes { get; set; }

        [Required(ErrorMessage = "Please enter the project budget.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter a valid budget amount.")]
        [Display(Name = "Project Budget")]
        public double BudgetAmount { get; set; }

        [Required(ErrorMessage = "Please enter the project location.")]
        [Display(Name = "Project Location")]
        public string Location { get; set; }
        public string Status { get; set; }
        public string Progress { get; set; }
    }
}