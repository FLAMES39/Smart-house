namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceOnboardingProfile
    {
        // Existing resources table fields
        public int AutoNumber { get; set; }
        public string? ProjectCode { get; set; }
        public int? ResourceId { get; set; }
        public string ResourceName { get; set; } = string.Empty;
        public string ResourceDescription { get; set; } = string.Empty;
        public string ResourceCost { get; set; } = string.Empty;
        public string ResourceLocation { get; set; } = string.Empty;
        public string ResourceType { get; set; } = string.Empty;
        public string ResourceAvailability { get; set; } = string.Empty;
        public string ResourceStatus { get; set; } = string.Empty;
        public string ContactName { get; set; } = string.Empty;
        public string ContactEmail { get; set; } = string.Empty;
        public string PhoneNo { get; set; } = string.Empty;
        public string ContactId { get; set; } = string.Empty;
        public string Role { get; set; } = string.Empty;
        public string Company { get; set; } = string.Empty;
        public string Notes { get; set; } = string.Empty;
        public string MaxUnits { get; set; } = string.Empty;
        public string Progressstatus { get; set; } = string.Empty;

        // Authentication/user link
        public string UserId { get; set; } = string.Empty;
        public string AppCode { get; set; } = string.Empty;
        public string CompanyCode { get; set; } = string.Empty;
        public string DatabaseCode { get; set; } = string.Empty;

        // Self-onboarding personal details
        public string Email { get; set; } = string.Empty;
        public string Tel { get; set; } = string.Empty;
        public string Address { get; set; } = string.Empty;
        public string Nationality { get; set; } = string.Empty;

        // Emergency contact
        public string EmergencyFullName { get; set; } = string.Empty;
        public string EmergencyEmail { get; set; } = string.Empty;
        public string EmergencyTel { get; set; } = string.Empty;
        public string EmergencyRelationship { get; set; } = string.Empty;
        public string EmergencyAddress { get; set; } = string.Empty;
        public string EmergencyCountry { get; set; } = string.Empty;
        public string EmergencyCity { get; set; } = string.Empty;

        // Next of kin
        public string KinFullName { get; set; } = string.Empty;
        public string KinEmail { get; set; } = string.Empty;
        public string KinTel { get; set; } = string.Empty;
        public string KinRelationship { get; set; } = string.Empty;
        public string KinAddress { get; set; } = string.Empty;
        public string KinStreet { get; set; } = string.Empty;
        public string KinCountry { get; set; } = string.Empty;
        public string KinCity { get; set; } = string.Empty;

        // Profile image
        public byte[]? Picture { get; set; }
        public string? PictureContentType { get; set; }

        // Child modules
        public List<ResourceEducationRecord> EducationRecords { get; set; } = new();
        public List<ResourceBenevolenceRecord> BenevolenceRecords { get; set; } = new();
        public List<ResourceStatutoryRecord> StatutoryRecords { get; set; } = new();

        // Onboarding control
        public ResourceOnboardingStep ActiveStep { get; set; } = ResourceOnboardingStep.Personal;
        public ResourceOnboardingStatus Status { get; set; } = ResourceOnboardingStatus.Draft;
    }
}
