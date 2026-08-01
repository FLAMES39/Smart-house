using SmartHouse.Modules.Approval.Model;

namespace SmartHouse.Modules.Approval.Interface
{
    public interface IPendingApprovalService
    {
        Task AddAsync(PendingApprovalModel approval);
        Task DeleteAsync(
            string refNo,
            string module,
            string? roleCode = null,
            string? subModule = null);

        Task<List<PendingApprovalModel>> GetAsync(
            string roleCode = "",
            string module = "",
            string refNo = "",
            string workflowCode = "",
            string senderCode = "",
            string subModule = "");

        Task<PendingApprovalModel?> GetCurrentAsync(string refNo, string module);

        Task<bool> ExistsAsync(string refNo, string module);

        Task MoveAsync(
            string refNo,
            string module,
            string workflowCode,
            string currentRoleCode,
            string? nextRoleCode,
            string senderCode,
            int? resourceId,
            string subModule);
    }
}
