using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskCompletionWorkflowCoordinator
{
    Task<TaskCompletionWorkflowRoute> ResolveRouteAsync(
        string requestedByUserId,
        CancellationToken cancellationToken = default);

    Task<TaskCompletionWorkflowRuntime> CreateRequestAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        TaskCompletionWorkflowRoute route,
        string projectCode,
        int taskId,
        Guid submissionCommandId,
        long submittedVersion,
        decimal previousProgress,
        decimal submittedWork,
        string submissionComment,
        string requestedByUserId,
        string appCode,
        DateTime requestedAtUtc,
        CancellationToken cancellationToken);
}
