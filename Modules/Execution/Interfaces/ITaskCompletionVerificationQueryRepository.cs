using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskCompletionVerificationQueryRepository
{
    Task<IReadOnlyList<TaskCompletionVerificationQueueItem>> GetPendingAsync(
        string? projectCode,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<TaskCompletionVerificationQueueItem>> GetRoleHistoryAsync(
        string? projectCode,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationDetails?> GetDetailsAsync(
        Guid submissionCommandId,
        string? projectCode,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationDetails?> GetRoleHistoryDetailsAsync(
        Guid submissionCommandId,
        string? projectCode,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationGovernance?> GetGovernanceAsync(
        Guid submissionCommandId,
        string? projectCode,
        CancellationToken cancellationToken = default);
}
