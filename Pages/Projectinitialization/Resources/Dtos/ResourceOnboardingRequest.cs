using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceOnboardingRequest
    {
        public string RequestNo { get; set; } = string.Empty;
        public ResourceOnboardingProfile Profile { get; set; } = new();
        public List<ResourceEducationRequest> EducationRecords { get; set; } = new();
        public List<ResourceBenevolenceRequest> BenevolenceRecords { get; set; } = new();
        public List<ResourceStatutoryRequest> StatutoryRecords { get; set; } = new();
        public string WorkflowCode { get; set; } = string.Empty;
        public string Remarks { get; set; } = string.Empty;
    }
}
