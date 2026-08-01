using SmartHouse.Modules.Execution.Commands;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Interfaces;

public interface ITaskProgressCommandService
{
    Task<ProgressCommandResult> RecordProgressAsync(
        RecordTaskProgressCommand command,
        CancellationToken cancellationToken = default);

    Task<ProgressCommandResult> SubmitForVerificationAsync(
        SubmitTaskForVerificationCommand command,
        CancellationToken cancellationToken = default);

    Task<ProgressCommandResult> VerifyCompletionAsync(
        VerifyTaskCompletionCommand command,
        CancellationToken cancellationToken = default);
}
