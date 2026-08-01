using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskReopenApprovalQueryRepository
{
    Task<TaskReopenApprovalSnapshot?> GetSnapshotAsync(
        string requestNo,
        string currentRoleCode,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<TaskReopenApprovalSnapshot?> GetActionedSnapshotAsync(
        string requestNo,
        string actionedByUserId,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenRoleDirectoryItem>> GetRoleDirectoryAsync(
        IReadOnlyCollection<string> roleCodes,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenWorkflowTrailItem>> GetWorkflowTrailAsync(
        string requestNo,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenApproverMemberItem>> GetApproverMembersAsync(
        IReadOnlyCollection<string> roleCodes,
        string appCode,
        string databaseCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenAssignedResourceItem>> GetAssignedResourcesAsync(
        string projectCode,
        int taskId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskReopenExecutionAuditItem>> GetExecutionAuditAsync(
        string projectCode,
        int taskId,
        CancellationToken cancellationToken = default);
}
