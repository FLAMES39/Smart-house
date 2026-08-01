using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskProgressRepository
{
    Task<TaskProgressCommandJournalRecord?> GetCommandForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        CancellationToken cancellationToken);

    Task<bool> TryInsertCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskProgressCommandEnvelope envelope,
        CancellationToken cancellationToken);

    Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        string commandStatus,
        string resultCode,
        string resultMessage,
        string resultJson,
        DateTime completedAtUtc,
        CancellationToken cancellationToken);

    Task<TaskProgressSnapshot?> GetTaskForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<TaskExecutionRecord?> GetExecutionStateForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<bool> HasChildTasksAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<VerificationSubmissionSnapshot?> GetCurrentVerificationSubmissionForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        long executionVersion,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskAssignmentReadinessSnapshot>> GetAssignmentsForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskDependencySnapshot>> GetPredecessorsForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        IReadOnlyCollection<int> predecessorTaskIds,
        CancellationToken cancellationToken);

    Task<int> UpdateTaskAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        decimal progress,
        decimal work,
        string? notes,
        string status,
        CancellationToken cancellationToken);

    Task<int> UpdateExecutionStateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        long expectedVersion,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
        string? verificationStatus,
        Guid commandId,
        string commandCode,
        string userId,
        DateTime changedAtUtc,
        CancellationToken cancellationToken);

    Task InsertProgressTimestampAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskProgressSnapshot task,
        decimal newProgress,
        decimal newWork,
        string newStatus,
        decimal projectProgress,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken);

    Task InsertExecutionHistoryAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
        string commandCode,
        TaskExecutionState previousState,
        TaskExecutionState newState,
        TaskExecutionPhase previousPhase,
        TaskExecutionPhase newPhase,
        decimal previousProgress,
        decimal newProgress,
        long previousVersion,
        long newVersion,
        string userId,
        DateTime occurredAtUtc,
        string source,
        string? comment,
        string? metadataJson,
        CancellationToken cancellationToken);

    Task InsertOutboxEventAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
        string eventType,
        string payloadJson,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken);

    Task<TaskHierarchyNode?> GetHierarchyNodeForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskHierarchyNode>> GetChildHierarchyNodesForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int parentTaskId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskHierarchyNode>> GetTopLevelHierarchyNodesForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        CancellationToken cancellationToken);

    Task<int> UpdateParentTaskRollupAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        decimal progress,
        decimal work,
        decimal duration,
        DateTime? startDate,
        DateTime? endDate,
        string status,
        CancellationToken cancellationToken);

    Task<decimal> GetProjectProgressForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        CancellationToken cancellationToken);

    Task<int> UpdateProjectProgressAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        decimal progress,
        CancellationToken cancellationToken);
}
