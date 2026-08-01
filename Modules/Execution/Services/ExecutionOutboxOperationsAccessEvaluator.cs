using SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Services;

public sealed class ExecutionOutboxOperationsAccessEvaluator
    : IExecutionOutboxOperationsAccessEvaluator
{
    public const string RightCode = "executionoutboxoperations";
    private readonly PermissionHelper _permissions;

    public ExecutionOutboxOperationsAccessEvaluator(
        PermissionHelper permissions)
    {
        _permissions = permissions
            ?? throw new ArgumentNullException(nameof(permissions));
    }

    public Task<bool> HasPermissionAsync(
        string databaseCode,
        ExecutionOutboxOperationsActor actor,
        string permissionCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(actor);
        ArgumentException.ThrowIfNullOrWhiteSpace(permissionCode);

        var accessRight = permissionCode switch
        {
            ExecutionOutboxOperationsPermissions.View => UserAccessRight.View,
            ExecutionOutboxOperationsPermissions.Operate => UserAccessRight.Edit,
            ExecutionOutboxOperationsPermissions.Replay => UserAccessRight.Approve,
            ExecutionOutboxOperationsPermissions.Ignore => UserAccessRight.Approve,
            _ => throw new ArgumentOutOfRangeException(
                nameof(permissionCode),
                permissionCode,
                "Unknown execution outbox operations permission.")
        };

        return _permissions.HasPermissionAsync(
            RightCode,
            accessRight,
            cancellationToken);
    }
}
