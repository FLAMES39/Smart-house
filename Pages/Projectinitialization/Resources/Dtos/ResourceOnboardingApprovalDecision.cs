namespace SmartHouse.Pages.Projectinitialization.Resources.Dtos
{
    public class ResourceOnboardingApprovalDecision
    {
        public string RequestNo { get; set; } = string.Empty;
        public int ResourceId { get; set; }
        public string Comment { get; set; } = string.Empty;
    }
}
