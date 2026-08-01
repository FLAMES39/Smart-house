using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskLifecycleCommandService
{
    Task<TaskLifecycleCommandResult> PauseAsync(PauseTaskCommand command, CancellationToken cancellationToken = default);
    Task<TaskLifecycleCommandResult> ResumeAsync(ResumeTaskCommand command, CancellationToken cancellationToken = default);
    Task<TaskLifecycleCommandResult> BlockAsync(BlockTaskCommand command, CancellationToken cancellationToken = default);
    Task<TaskLifecycleCommandResult> UnblockAsync(UnblockTaskCommand command, CancellationToken cancellationToken = default);
    Task<TaskLifecycleCommandResult> CancelAsync(CancelTaskCommand command, CancellationToken cancellationToken = default);
    Task<TaskLifecycleCommandResult> RestoreCancelledAsync(RestoreCancelledTaskCommand command, CancellationToken cancellationToken = default);
}
