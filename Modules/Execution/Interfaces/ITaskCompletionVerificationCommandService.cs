using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskCompletionVerificationCommandService
{
    Task<ProgressCommandResult> ApproveAsync(VerifyTaskCompletionCommand command,CancellationToken cancellationToken = default);
    Task<ProgressCommandResult> ReturnForReworkAsync(ReturnTaskForReworkCommand command,CancellationToken cancellationToken = default);
}
