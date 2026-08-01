using SmartHouse.Pages.Projectinitialization.Resources.Models;

namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceProfileView
    {
        public ResourceOnboardingProfile Profile { get; set; } = new();
        public List<ResourceEducationRequest> EducationRecords { get; set; } = new();
        public List<ResourceBenevolenceRequest> BenevolenceRecords { get; set; } = new();
        public List<ResourceStatutoryRequest> StatutoryRecords { get; set; } = new();
        public List<ResourceProfileDocumentView> Documents { get; set; } = new();
        public bool HasPendingApproval { get; set; }
        public string DisplayName => string.IsNullOrWhiteSpace(Profile.ResourceName)
            ? $"Resource {Profile.ResourceId}"
            : Profile.ResourceName;
        public string DisplayRole => string.IsNullOrWhiteSpace(Profile.Role)
            ? "Resource"
            : Profile.Role;
        public string WorkflowCode { get; set; } = string.Empty;
        public string WorkflowDescription { get; set; } = string.Empty;
        public string FinalApprovalRoleCode { get; set; } = string.Empty;
        public string FinalApprovalRoleDescription { get; set; } = string.Empty;

        public string FinalApproverUserId { get; set; } = string.Empty;
        public string FinalApproverName { get; set; } = string.Empty;
        public byte[]? FinalApproverPicture { get; set; }
        public string? FinalApproverPictureContentType { get; set; }
    }
}
