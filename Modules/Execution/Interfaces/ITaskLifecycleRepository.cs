using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskLifecycleRepository
{
    Task<TaskProgressCommandJournalRecord?> GetCommandForUpdateAsync(IDbConnection connection, IDbTransaction transaction, Guid commandId, CancellationToken cancellationToken);
    Task<bool> TryInsertCommandAsync(IDbConnection connection, IDbTransaction transaction, TaskProgressCommandEnvelope envelope, CancellationToken cancellationToken);
    Task CompleteCommandAsync(IDbConnection connection, IDbTransaction transaction, Guid commandId, string commandStatus, string resultCode, string resultMessage, string resultJson, DateTime completedAtUtc, CancellationToken cancellationToken);
    Task<TaskLifecycleTaskSnapshot?> GetTaskForUpdateAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, CancellationToken cancellationToken);
    Task<TaskExecutionRecord?> GetExecutionForUpdateAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, CancellationToken cancellationToken);
    Task<bool> HasChildrenAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TaskAssignmentReadinessSnapshot>> GetAssignmentsForUpdateAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, CancellationToken cancellationToken);
    Task<IReadOnlyList<TaskDependencySnapshot>> GetPredecessorsForUpdateAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, IReadOnlyCollection<int> taskIds, CancellationToken cancellationToken);
    Task<int> UpdateLegacyTaskAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, string status, decimal? progress, CancellationToken cancellationToken);
    Task<int> UpdateLifecycleStateAsync(IDbConnection connection, IDbTransaction transaction, string projectCode, int taskId, long expectedVersion, TaskExecutionState newState, TaskExecutionPhase newPhase, TaskExecutionState? previousOperationalState, string? reasonCode, string? reason, string? ownerUserId, DateTime? expectedResolutionAtUtc, string? verificationStatus, string? blockReasonCode, string? blockReason, DateTime? pausedAtUtc, DateTime? blockedAtUtc, DateTime? cancelledAtUtc, DateTime? reopenedAtUtc, string? lifecycleMetadataJson, Guid commandId, string commandCode, string userId, DateTime changedAtUtc, CancellationToken cancellationToken);
    Task InsertHistoryAsync(IDbConnection connection, IDbTransaction transaction, Guid eventId, Guid commandId, Guid correlationId, TaskLifecycleTaskSnapshot task, string commandCode, TaskExecutionRecord previousExecution, TaskExecutionState newState, TaskExecutionPhase newPhase, decimal newProgress, long newVersion, string userId, DateTime occurredAtUtc, string source, string? comment, string? metadataJson, CancellationToken cancellationToken);
    Task InsertOutboxAsync(IDbConnection connection, IDbTransaction transaction, Guid eventId, Guid commandId, Guid correlationId, string projectCode, int taskId, string eventType, string payloadJson, DateTime occurredAtUtc, CancellationToken cancellationToken);
}
