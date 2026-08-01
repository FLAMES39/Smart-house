using SmartHouse.Modules.Workflow.Model;

namespace SmartHouse.Modules.Workflow.Interface
{
    public interface IWorkflowService
    {
        Task<WorkflowDefinition?> GetActiveWorkflowAsync(string flowTypeCode);
        Task<WorkflowDefinition?> GetWorkflowByCodeAsync(string workflowCode);
        Task<IReadOnlyList<WorkflowDefinition>> GetWorkflowsByRoleAsync(string flowTypeCode, string roleCode);
        Task<bool> WorkflowContainsRoleAsync(string workflowCode, string roleCode);
        Task<int> GetRoleLevelAsync(string workflowCode, string roleCode);
        Task<string?> GetNextRoleAsync(string workflowCode, string currentRoleCode);
        Task<string> GetCurrentUserWorkflowRoleCodeAsync();
    }
}
