using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceOnboardingReview
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;
        public DateTime RequestDate { get; set; }
        public ResourceOnboardingProfile Profile { get; set; } = new();
        public List<ResourceEducationRecord> EducationRecords { get; set; } = new();
        public List<ResourceBenevolenceRecord> BenevolenceRecords { get; set; } = new();
        public List<ResourceStatutoryRecord> StatutoryRecords { get; set; } = new();
    }
}
