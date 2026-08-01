namespace SmartHouse.Modules.Approval.Model
{
    public class PendingApprovalModel
    {
        public int AutoNumber { get; set; }
        public string Module { get; set; } = string.Empty;
        public string RefNo { get; set; } = string.Empty;
        public string RoleCode { get; set; } = string.Empty;
        public string WorkflowCode { get; set; } = string.Empty;
        public DateTime TimeStamp { get; set; }
        public string RefCode { get; set; } = string.Empty;
        public string SenderCode { get; set; } = string.Empty;
        public int? ResourceId { get; set; }
        public string SubModule { get; set; } = string.Empty;
    }
}
