using SmartHouse.Modules.Execution.Governance.Platform.Constants;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;

namespace SmartHouse.Modules.Execution.Governance.Platform.Services;

public sealed class WorkflowIntegrityService : IWorkflowIntegrityService
{
    private readonly IWorkflowIntegrityRepository _repository;
    private readonly PermissionHelper _permissions;
    public WorkflowIntegrityService(IWorkflowIntegrityRepository repository, PermissionHelper permissions){_repository=repository;_permissions=permissions;}
    public async Task<WorkflowIntegrityScanResult> ScanAsync(WorkflowIntegrityScanRequest request,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(request);
        if(!await _permissions.HasPermissionAsync(ExecutionGovernanceRights.RightCode,UserAccessRight.View,cancellationToken)) throw new UnauthorizedAccessException("You do not have permission to run workflow integrity scans.");
        return await _repository.ScanAsync(request with{DatabaseCode=request.DatabaseCode.Trim()},cancellationToken);
    }
    public async Task<GovernanceOperationResult> RepairAsync(WorkflowRepairCommand command,CancellationToken cancellationToken=default)
    {
        ArgumentNullException.ThrowIfNull(command);
        if(command.IssueId==Guid.Empty||command.OperationId==Guid.Empty||string.IsNullOrWhiteSpace(command.DatabaseCode)||string.IsNullOrWhiteSpace(command.Actor.UserId)||string.IsNullOrWhiteSpace(command.ReasonCode)||string.IsNullOrWhiteSpace(command.Justification)||command.Justification.Trim().Length<10) return new(){OperationId=command.OperationId,Succeeded=false,ResultCode="InvalidCommand",Message="Issue, operation, database, actor, reason and a detailed justification are required."};
        if(!await _permissions.HasPermissionAsync(ExecutionGovernanceRights.RightCode,UserAccessRight.Approve,cancellationToken)) return new(){OperationId=command.OperationId,Succeeded=false,ResultCode="AccessDenied",Message="You do not have permission to repair workflow integrity issues."};
        return await _repository.RepairAsync(command with{DatabaseCode=command.DatabaseCode.Trim(),ReasonCode=command.ReasonCode.Trim(),Justification=command.Justification.Trim()},cancellationToken);
    }
}
