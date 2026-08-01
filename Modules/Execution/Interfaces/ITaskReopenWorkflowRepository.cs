using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskReopenWorkflowRepository
{
    Task<bool> TryInsertRequestAsync(IDbConnection connection, IDbTransaction transaction, TaskReopenWorkflowRuntime request, string activeKey, CancellationToken cancellationToken);
    Task<TaskReopenWorkflowRuntime?> GetRequestForUpdateAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, CancellationToken cancellationToken);
    Task<bool> HasPendingRequestForTaskAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, CancellationToken cancellationToken);
    Task InsertPendingApprovalAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, string roleCode, string workflowCode, string senderCode, string resourceContactId, CancellationToken cancellationToken);
    Task MovePendingApprovalAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, string currentRoleCode, string? nextRoleCode, string workflowCode, string senderCode, string resourceContactId, CancellationToken cancellationToken);
    Task InsertWorkflowTrailAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, string resourceContactId, string workflowCode, string appCode, string action, int level, string roleName, string rolecode, string comment, CancellationToken cancellationToken);
    Task<int> AdvanceRequestAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, long expectedRowVersion, string nextRoleCode, int approvalLevel, string userId, string roleCode, string comment, DateTime occurredAtUtc, CancellationToken cancellationToken);
    Task<int> FinalizeRequestAsync(IDbConnection connection, IDbTransaction transaction, string requestNo, long expectedRowVersion, string status, int approvalLevel, string userId, string roleCode, string comment, DateTime occurredAtUtc, CancellationToken cancellationToken);
    Task<IReadOnlyList<TaskReopenRequestRow>> QueryAsync(string? currentRoleCode, string? requestedByUserId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TaskReopenRequestRow>> QueryActionedByUserAsync(string userId, string appCode, CancellationToken cancellationToken);
}
