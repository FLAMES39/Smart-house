//using SmartHouse.Modules.Execution.Intelligence.Constants;
using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ExecutionIntelligenceAccessEvaluator : IExecutionIntelligenceAccessEvaluator
{
    private readonly ICurrentExecutionActor _actor; private readonly IExecutionIntelligencePermissionGateway _permissions;
    public ExecutionIntelligenceAccessEvaluator(ICurrentExecutionActor actor,IExecutionIntelligencePermissionGateway permissions){_actor=actor;_permissions=permissions;}
    public Task DemandViewAsync(string databaseCode,string? projectCode,CancellationToken cancellationToken=default)=>Demand(databaseCode,projectCode,"View",cancellationToken);
    public Task DemandOperateAsync(string databaseCode,string? projectCode,CancellationToken cancellationToken=default)=>Demand(databaseCode,projectCode,"Approve",cancellationToken);
    public Task DemandAdminAsync(string databaseCode,CancellationToken cancellationToken=default)=>Demand(databaseCode,null,"Create",cancellationToken);
    private async Task Demand(string db,string? project,string action,CancellationToken token)
    {
        var actor=await _actor.GetAsync(token); if(!string.Equals(actor.DatabaseCode,db,StringComparison.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("Cross-tenant intelligence access is denied.");
        if(!actor.IsAdministrator&&project is not null&&!actor.ProjectCodes.Contains(project,StringComparer.OrdinalIgnoreCase)) throw new UnauthorizedAccessException("The project is outside the current user scope.");
        if(!actor.IsAdministrator&&!await _permissions.HasAsync(ExecutionIntelligenceConstants.RightCode,action,token)) throw new UnauthorizedAccessException($"Execution intelligence {action} permission is required.");
    }
}
public interface IExecutionIntelligencePermissionGateway { Task<bool> HasAsync(string rightCode,string action,CancellationToken cancellationToken=default); }
