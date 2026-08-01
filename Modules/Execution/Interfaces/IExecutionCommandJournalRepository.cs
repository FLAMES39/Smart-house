using SmartHouse.Modules.Execution.Governance.Models;
using System.Data;

namespace SmartHouse.Modules.Execution.Governance.Interfaces;

public interface IExecutionCommandJournalRepository
{
    Task<BeginExecutionCommandJournalResult> BeginAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        BeginExecutionCommandJournalRequest request,
        CancellationToken cancellationToken = default);

    Task<ExecutionCommandJournalEntry?> GetForUpdateAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        Guid commandId,
        CancellationToken cancellationToken = default);

    Task CompleteAsync(
        IDbConnection connection,
        IDbTransaction transaction,
        CompleteExecutionCommandJournalRequest request,
        CancellationToken cancellationToken = default);
}
