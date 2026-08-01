using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Resources
{
    public class ResourceDetails
    {
        [Required(ErrorMessage = "Please enter Resource ID.")]
        [Display(Name = "Resource ID")]
        public string ResourceID { get; set; }

        [Required(ErrorMessage = "Please enter Resource name.")]
        [Display(Name = "Resource Name")]
        public string ResourceName { get; set; }

        [Required(ErrorMessage = "Please enter Resource description.")]
        [Display(Name = "Resource Description")]
        public string ResourceDescription { get; set; }

        [Required(ErrorMessage = "Please enter the resource cost.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter a valid Resource Cost.")]
        [Display(Name = "Resource Cost")]
        public double ResourceCost { get; set; }

        [Required(ErrorMessage = "Please enter Resource Location.")]
        [Display(Name = "Resource Location")]
        public string ResourceLocation { get; set; }

        [Required(ErrorMessage = "Please enter Resource Type.")]
        [Display(Name = "Resource Type")]
        public string ResourceType { get; set; }

        [Required(ErrorMessage = "Please enter Resource Availability.")]
        [Display(Name = "Resource Availability")]
        public string ResourceAvailability { get; set; }

        [Required(ErrorMessage = "Please enter Resource Status.")]
        [Display(Name = "Resource Status")]
        public string ResourceStatus { get; set; }

        [Required(ErrorMessage = "Please enter Resource Max Units.")]
        [Range(0, double.MaxValue, ErrorMessage = "Please enter a valid Resource Max Units.")]
        [Display(Name = "Resource Maximum Units")]
        public double MaxUnits { get; set; }

        [Required(ErrorMessage = "Please enter Contact ID")]
        [Display(Name = "Contact Id")]
        public String ContactId { get; set; }

        [Required(ErrorMessage = "Please enter contact name.")]
        [Display(Name = "Contact Name")]
        public string ContactName { get; set; }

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
        [Display(Name = "Parent Resource")]
        public int? ParentResourceId { get; set; }
    }
}