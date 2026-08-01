using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.SignalR;
using SmartHouse.Modules.Execution.Integration.Interfaces;

namespace SmartHouse.Modules.Execution.Integration.Realtime;

[Authorize]
public sealed class ExecutionRealtimeHub : Hub
{
    private readonly IExecutionRealtimeAuthorizationService _authorization;

    public ExecutionRealtimeHub(IExecutionRealtimeAuthorizationService authorization)
    {
        _authorization = authorization
            ?? throw new ArgumentNullException(
                nameof(authorization));
    }

    public async Task JoinProjectAsync(string projectCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            projectCode);

        var result =
            await _authorization.AuthorizeProjectAsync(
                Context.User
                    ?? throw new HubException(
                        "Authenticated user context is missing."),
                projectCode,
                Context.ConnectionAborted);

        if (!result.Allowed)
        {
            throw new HubException(
                "You are not authorized to subscribe " +
                "to this project.");
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ExecutionRealtimeGroupNames.Project(
                result.DatabaseCode,
                projectCode),
            Context.ConnectionAborted);
    }

    public async Task LeaveProjectAsync(
        string projectCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            projectCode);

        var result =
            await _authorization.AuthorizeProjectAsync(
                Context.User
                    ?? throw new HubException(
                        "Authenticated user context is missing."),
                projectCode,
                Context.ConnectionAborted);

        if (string.IsNullOrWhiteSpace(
                result.DatabaseCode))
        {
            return;
        }

        await Groups.RemoveFromGroupAsync(
            Context.ConnectionId,
            ExecutionRealtimeGroupNames.Project(
                result.DatabaseCode,
                projectCode),
            Context.ConnectionAborted);
    }

    public async Task JoinCurrentResourceAsync()
    {
        var result =
            await _authorization
                .AuthorizeCurrentResourceAsync(
                    Context.User
                        ?? throw new HubException(
                            "Authenticated user context is missing."),
                    Context.ConnectionAborted);

        if (!result.Allowed)
        {
            throw new HubException(
                "You are not authorized to subscribe " +
                "to this resource.");
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ExecutionRealtimeGroupNames.Resource(
                result.DatabaseCode,
                result.ResourceId),
            Context.ConnectionAborted);
    }

    public async Task JoinCurrentWorkflowRoleAsync()
    {
        var result =
            await _authorization
                .AuthorizeCurrentWorkflowRoleAsync(
                    Context.User
                        ?? throw new HubException(
                            "Authenticated user context is missing."),
                    Context.ConnectionAborted);

        if (!result.Allowed)
        {
            throw new HubException(
                "You are not authorized to subscribe " +
                "to a workflow role.");
        }

        await Groups.AddToGroupAsync(
            Context.ConnectionId,
            ExecutionRealtimeGroupNames.WorkflowRole(
                result.DatabaseCode,
                result.RoleCode),
            Context.ConnectionAborted);
    }
}
