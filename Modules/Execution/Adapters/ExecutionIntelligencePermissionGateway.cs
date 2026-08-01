using SmartHouse.Modules.Execution.Intelligence.Services;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class ExecutionIntelligencePermissionGateway : IExecutionIntelligencePermissionGateway
{
    private readonly PermissionHelper _permissions;
    public ExecutionIntelligencePermissionGateway(PermissionHelper permissions) =>
        _permissions = permissions ?? throw new ArgumentNullException(nameof(permissions));

    public Task<bool> HasAsync(string rightCode, string action, CancellationToken cancellationToken = default)
    {
        if (!Enum.TryParse<UserAccessRight>(action, true, out var parsed))
            return Task.FromResult(false);
        return _permissions.HasPermissionAsync(rightCode, parsed, cancellationToken);
    }
}
