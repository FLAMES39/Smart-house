using SmartHouse.Modules.Execution.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskRollupService
{
    Task<(IReadOnlyList<ParentRollupResult> Parents, ProjectProgressResult Project)>
        RecalculateAsync(
            IDbConnection connection,
            IDbTransaction transaction,
            string projectCode,
            int changedTaskId,
            Guid commandId,
            Guid correlationId,
            string userId,
            string source,
            DateTime occurredAtUtc,
            CancellationToken cancellationToken);
}
