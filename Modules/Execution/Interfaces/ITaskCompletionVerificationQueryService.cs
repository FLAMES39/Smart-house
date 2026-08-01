using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskCompletionVerificationQueryService
{
    Task<TaskCompletionVerificationQueueResult> GetPendingAsync(
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationQueueResult> GetRoleHistoryAsync(
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationDetails?> GetDetailsAsync(
        Guid submissionCommandId,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationDetails?> GetRoleHistoryDetailsAsync(
        Guid submissionCommandId,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionVerificationGovernance?> GetGovernanceAsync(
        Guid submissionCommandId,
        CancellationToken cancellationToken = default);
}
