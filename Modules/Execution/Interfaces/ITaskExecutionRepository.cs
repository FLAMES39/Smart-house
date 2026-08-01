using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskExecutionRepository
{
    Task<ExecutionCommandJournalRecord?> GetCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        CancellationToken cancellationToken);

    Task<bool> TryInsertCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        StartTaskCommand command,
        string projectCode,
        string requestedByUserId,
        Guid correlationId,
        string requestJson,
        DateTime requestedAtUtc,
        CancellationToken cancellationToken);

    Task<TaskExecutionTaskSnapshot?> GetTaskForUpdateAsync(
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

    Task InsertInitialExecutionStateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskExecutionTaskSnapshot task,
        string userId,
        DateTime changedAtUtc,
        CancellationToken cancellationToken);

    Task<bool> HasChildTasksAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken);

    Task<IReadOnlyList<TaskAssignmentSnapshot>> GetAssignmentsForUpdateAsync(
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

    Task<int> UpdateLegacyTaskStatusAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        string projectCode,
        int taskId,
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
        Guid commandId,
        string commandCode,
        string userId,
        DateTime changedAtUtc,
        CancellationToken cancellationToken);

    Task InsertHistoryAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        TaskExecutionTaskSnapshot task,
        TaskExecutionRecord previousState,
        TaskExecutionState newState,
        TaskExecutionPhase newPhase,
        long newVersion,
        string userId,
        string source,
        string? comment,
        DateTime performedAtUtc,
        CancellationToken cancellationToken);

    Task InsertOutboxEventAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid eventId,
        Guid commandId,
        Guid correlationId,
        string projectCode,
        int taskId,
        string payloadJson,
        DateTime occurredAtUtc,
        CancellationToken cancellationToken);

    Task CompleteCommandAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        string status,
        string resultCode,
        string resultMessage,
        string resultJson,
        DateTime completedAtUtc,
        CancellationToken cancellationToken);
}