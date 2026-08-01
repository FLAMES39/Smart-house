using SmartHouse.Modules.Execution.Governance.OutboxOperations.Commands;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Services;

public sealed class ExecutionOutboxOperationsService
    : IExecutionOutboxOperationsService
{
    private const int MinimumCommentLength = 10;
    private const int MaximumCommentLength = 2000;

    private readonly IConfiguredDatabaseCatalog _databaseCatalog;
    private readonly IExecutionOutboxOperationsRepository _repository;
    private readonly IExecutionOutboxOperationsAccessEvaluator _access;
    private readonly ILogger<ExecutionOutboxOperationsService> _logger;

    public ExecutionOutboxOperationsService(
        IConfiguredDatabaseCatalog databaseCatalog,
        IExecutionOutboxOperationsRepository repository,
        IExecutionOutboxOperationsAccessEvaluator access,
        ILogger<ExecutionOutboxOperationsService> logger)
    {
        _databaseCatalog = databaseCatalog
            ?? throw new ArgumentNullException(nameof(databaseCatalog));
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<ExecutionOutboxOperationResult> RequeueDeadLetterAsync(
        RequeueDeadLetterEventCommand command,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            command,
            ExecutionOutboxOperationsPermissions.Replay,
            _repository.RequeueDeadLetterAsync,
            cancellationToken);

    public Task<ExecutionOutboxOperationResult> ReplayHandlerAsync(
        ReplayExecutionHandlerCommand command,
        CancellationToken cancellationToken = default)
    {
        var invalid = ValidateCommand(command);
        if (invalid is not null)
            return Task.FromResult(invalid);

        if (string.IsNullOrWhiteSpace(command.HandlerName))
        {
            return Task.FromResult(Invalid(
                command,
                "Handler name is required."));
        }

        return ExecuteValidatedAsync(
            command,
            ExecutionOutboxOperationsPermissions.Replay,
            _repository.ReplayHandlerAsync,
            cancellationToken);
    }

    public Task<ExecutionOutboxOperationResult> IgnoreEventAsync(
        IgnoreExecutionOutboxEventCommand command,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            command,
            ExecutionOutboxOperationsPermissions.Ignore,
            _repository.IgnoreEventAsync,
            cancellationToken);

    public Task<ExecutionOutboxOperationResult> ReleaseExpiredLeaseAsync(
        ReleaseExecutionOutboxLeaseCommand command,
        CancellationToken cancellationToken = default) =>
        ExecuteAsync(
            command,
            ExecutionOutboxOperationsPermissions.Operate,
            _repository.ReleaseExpiredLeaseAsync,
            cancellationToken);

    private Task<ExecutionOutboxOperationResult> ExecuteAsync<TCommand>(
        TCommand command,
        string permissionCode,
        Func<TCommand, CancellationToken, Task<ExecutionOutboxOperationResult>> operation,
        CancellationToken cancellationToken)
        where TCommand : ExecutionOutboxOperationCommand
    {
        var invalid = ValidateCommand(command);
        return invalid is not null
            ? Task.FromResult(invalid)
            : ExecuteValidatedAsync(
                command,
                permissionCode,
                operation,
                cancellationToken);
    }

    private async Task<ExecutionOutboxOperationResult> ExecuteValidatedAsync<TCommand>(
        TCommand command,
        string permissionCode,
        Func<TCommand, CancellationToken, Task<ExecutionOutboxOperationResult>> operation,
        CancellationToken cancellationToken)
        where TCommand : ExecutionOutboxOperationCommand
    {
        var databaseCode =
            _databaseCatalog.RequireConfiguredDatabaseCode(
                command.DatabaseCode);

        if (!await _access.HasPermissionAsync(
                databaseCode,
                command.Actor,
                permissionCode,
                cancellationToken))
        {
            return new ExecutionOutboxOperationResult
            {
                OperationId = command.OperationId,
                EventId = command.EventId,
                ResultCode = ExecutionOutboxOperationResultCodes.AccessDenied,
                Message = "You do not have permission to perform this outbox operation."
            };
        }

        try
        {
            var normalized = command with
            {
                DatabaseCode = databaseCode,
                ReasonCode = command.ReasonCode.Trim(),
                Comment = command.Comment.Trim(),
                Actor = command.Actor with
                {
                    UserId = command.Actor.UserId.Trim(),
                    DisplayName = command.Actor.DisplayName?.Trim(),
                    IpAddress = command.Actor.IpAddress?.Trim(),
                    UserAgent = command.Actor.UserAgent?.Trim()
                }
            };

            return await operation((TCommand)normalized, cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Execution outbox administrative operation failed. DatabaseCode: {DatabaseCode}, OperationId: {OperationId}, EventId: {EventId}, CommandType: {CommandType}, ActorUserId: {ActorUserId}",
                databaseCode,
                command.OperationId,
                command.EventId,
                typeof(TCommand).Name,
                command.Actor.UserId);

            return new ExecutionOutboxOperationResult
            {
                OperationId = command.OperationId,
                EventId = command.EventId,
                ResultCode = ExecutionOutboxOperationResultCodes.UnexpectedFailure,
                Message = "The outbox operation failed unexpectedly. Review the server logs before retrying."
            };
        }
    }

    private static ExecutionOutboxOperationResult? ValidateCommand(
        ExecutionOutboxOperationCommand? command)
    {
        if (command is null)
        {
            return new ExecutionOutboxOperationResult
            {
                ResultCode = ExecutionOutboxOperationResultCodes.InvalidCommand,
                Message = "The outbox operation command is required."
            };
        }

        if (command.OperationId == Guid.Empty)
            return Invalid(command, "Operation ID is required.");

        if (command.EventId == Guid.Empty)
            return Invalid(command, "Event ID is required.");

        if (string.IsNullOrWhiteSpace(command.DatabaseCode))
            return Invalid(command, "Database code is required.");

        if (string.IsNullOrWhiteSpace(command.Actor.UserId))
            return Invalid(command, "Authenticated actor user ID is required.");

        if (string.IsNullOrWhiteSpace(command.ReasonCode))
            return Invalid(command, "Reason code is required.");

        if (string.IsNullOrWhiteSpace(command.Comment) ||
            command.Comment.Trim().Length < MinimumCommentLength)
        {
            return Invalid(
                command,
                $"A justification of at least {MinimumCommentLength} characters is required.");
        }

        if (command.Comment.Trim().Length > MaximumCommentLength)
            return Invalid(command, $"Comment cannot exceed {MaximumCommentLength} characters.");

        return null;
    }

    private static ExecutionOutboxOperationResult Invalid(
        ExecutionOutboxOperationCommand command,
        string message) =>
        new()
        {
            OperationId = command.OperationId,
            EventId = command.EventId,
            ResultCode = ExecutionOutboxOperationResultCodes.InvalidCommand,
            Message = message
        };
}
