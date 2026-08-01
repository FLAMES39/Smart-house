using System.ComponentModel.DataAnnotations;

namespace SmartHouse.Pages.Projectinitialization.Resources
{
    public class ResourceModel
    {        
        public string ResourceId { get; set; }
		[Required(ErrorMessage = "Resource Name is required")]
        public string ResourceName { get; set; }
        public string ResourceType { get; set; }
        public decimal ResourceCost { get; set; }
        public decimal MaxUnits { get; set; }
        public string ResourceAvailability { get; set; }
        public string ResourceStatus{ get; set; }
        public string ResourceLocation { get; set; }
		public string ProjectCode { get; set; }
        public int? ParentResourceId { get; set; }
        public string ParentResourceName { get; set; } = string.Empty;

    }
}
