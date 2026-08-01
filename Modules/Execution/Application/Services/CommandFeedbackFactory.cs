using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.Application.Services;

public static class CommandFeedbackFactory
{
    public static CommandFeedback From(
        ProgressCommandResult result) => new()
        {
            Succeeded = result.Succeeded,
            IsConcurrencyConflict = string.Equals(
            result.Code,
            ExecutionResultCodes.ConcurrencyConflict,
            StringComparison.Ordinal),
            Code = result.Code,
            Message = result.Message,
            Issues = result.Issues
            ?? Array.Empty<ExecutionValidationIssue>()
        };

    public static CommandFeedback From(
        TaskLifecycleCommandResult result) => new()
        {
            Succeeded = result.Succeeded,
            IsConcurrencyConflict = string.Equals(
            result.Code,
            ExecutionResultCodes.ConcurrencyConflict,
            StringComparison.Ordinal),
            Code = result.Code,
            Message = result.Message,
            Issues = result.Issues
            ?? Array.Empty<ExecutionValidationIssue>()
        };

    public static CommandFeedback From(
        TaskReopenRequestResult result) => new()
        {
            Succeeded = result.Succeeded,
            IsConcurrencyConflict = string.Equals(
            result.Code,
            ExecutionResultCodes.ConcurrencyConflict,
            StringComparison.Ordinal),
            Code = result.Code,
            Message = result.Message,
            Issues = result.Issues
            ?? Array.Empty<ExecutionValidationIssue>()
        };

    public static CommandFeedback From(
        ExecutionCommandResult result) => new()
        {
            Succeeded = result.Succeeded,
            IsConcurrencyConflict = string.Equals(
            result.Code,
            ExecutionResultCodes.ConcurrencyConflict,
            StringComparison.Ordinal),
            Code = result.Code,
            Message = result.Message,
            Issues = result.Issues
            ?? Array.Empty<ExecutionValidationIssue>()
        };
}