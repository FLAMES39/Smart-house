namespace SmartHouse.Pages.Projectinitialization.Resources.Models
{
    public class ResourceWorkflowSidebarInfo
    {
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
