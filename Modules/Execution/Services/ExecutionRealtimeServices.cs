using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.SignalR;
using Microsoft.AspNetCore.SignalR.Client;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Realtime;
using SmartHouse.Modules.Security.Identity.Claims;
using System.Security.Claims;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionRealtimeAuthorizationService
    : IExecutionRealtimeAuthorizationService
{
    private readonly IExecutionIntegrationRepository
        _repository;

    public ExecutionRealtimeAuthorizationService(
        IExecutionIntegrationRepository repository)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<(bool Allowed, string DatabaseCode)>AuthorizeProjectAsync(ClaimsPrincipal user,string projectCode,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        var databaseCode = GetRequiredClaim(
            user,
            ApplicationClaimTypes.DatabaseCode);

        var userId = GetRequiredClaim(
            user,
            ApplicationClaimTypes.UserId);

        if (string.IsNullOrWhiteSpace(databaseCode) ||
            string.IsNullOrWhiteSpace(userId))
        {
            return (false, string.Empty);
        }

        var allowed =
            await _repository.UserCanAccessProjectAsync(
                databaseCode,
                userId,
                projectCode.Trim(),
                cancellationToken);

        return (allowed, databaseCode);
    }

    public async Task<(bool Allowed,string DatabaseCode,string RoleCode)>AuthorizeCurrentWorkflowRoleAsync(ClaimsPrincipal user,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var databaseCode = GetRequiredClaim(
            user,
            ApplicationClaimTypes.DatabaseCode);

        var userId = GetRequiredClaim(
            user,
            ApplicationClaimTypes.UserId);

        if (string.IsNullOrWhiteSpace(databaseCode) ||
            string.IsNullOrWhiteSpace(userId))
        {
            return (
                false,
                string.Empty,
                string.Empty);
        }

        var role =
            await _repository.GetUserWorkflowRoleAsync(
                databaseCode,
                userId,
                cancellationToken);

        return string.IsNullOrWhiteSpace(role)
            ? (false, databaseCode, string.Empty)
            : (true, databaseCode, role.Trim());
    }

    //public Task<(bool Allowed,string DatabaseCode,string ResourceId)>AuthorizeCurrentResourceAsync(ClaimsPrincipal user,CancellationToken cancellationToken = default)
    //{
    //    ArgumentNullException.ThrowIfNull(user);
    //    cancellationToken.ThrowIfCancellationRequested();

    //    var databaseCode = GetRequiredClaim(
    //        user,
    //        ApplicationClaimTypes.DatabaseCode);

    //    var resourceId = GetRequiredClaim(
    //        user,
    //        ApplicationClaimTypes.UserId);

    //    var allowed =
    //        !string.IsNullOrWhiteSpace(databaseCode) &&
    //        !string.IsNullOrWhiteSpace(resourceId);

    //    return Task.FromResult(
    //        (
    //            allowed,
    //            allowed ? databaseCode : string.Empty,
    //            allowed ? resourceId : string.Empty
    //        ));
    //}
    public async Task<(bool Allowed,string DatabaseCode,string ResourceId)>AuthorizeCurrentResourceAsync(ClaimsPrincipal user,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        var databaseCode = GetRequiredClaim(user,ApplicationClaimTypes.DatabaseCode);
        var userId = GetRequiredClaim(user,ApplicationClaimTypes.UserId);
        if (string.IsNullOrWhiteSpace(databaseCode) ||
            string.IsNullOrWhiteSpace(userId))
        {
            return (
                false,
                string.Empty,
                string.Empty);
        }
        var resource = await _repository.GetResourceForUserAsync(databaseCode,userId,projectCode: null, cancellationToken:
            cancellationToken);
        if (resource is null ||
            string.IsNullOrWhiteSpace(resource.ResourceId))
        {
            return (
                false,
                databaseCode,
                string.Empty);
        }

        return (
            true,
            databaseCode,
            resource.ResourceId.Trim());
    }

    private static string GetRequiredClaim(
        ClaimsPrincipal user,
        string claimType)
    {
        return user.FindFirst(claimType)
            ?.Value
            ?.Trim()
            ?? string.Empty;
    }
}

public sealed class ExecutionRealtimePublisher: IExecutionRealtimePublisher
{
    private readonly IHubContext<ExecutionRealtimeHub> _hub;
    private readonly IExecutionIntegrationRepository _repository;

    public ExecutionRealtimePublisher(
        IHubContext<ExecutionRealtimeHub> hub,
        IExecutionIntegrationRepository repository)
    {
        _hub = hub
            ?? throw new ArgumentNullException(nameof(hub));

        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task PublishAsync(ExecutionEventData eventData,CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        var topics =
            ExecutionEventCatalog.ResolveRealtimeTopics(
                eventData.EventType);

        var roleCodes = new HashSet<string>(
            StringComparer.OrdinalIgnoreCase);

        AddRole(roleCodes, eventData.CurrentRoleCode);
        AddRole(roleCodes, eventData.NextRoleCode);

        if (string.Equals(
                eventData.EventType,
                "TaskSubmittedForVerification",
                StringComparison.OrdinalIgnoreCase))
        {
            var identity =
                await _repository.ResolveIdentityAsync(
                    eventData.DatabaseCode,
                    eventData,
                    cancellationToken);

            var policies =
                await _repository.GetPoliciesAsync(
                    eventData.DatabaseCode,
                    identity.CompanyCode,
                    eventData.EventType,
                    cancellationToken);

            foreach (var policy in policies.Where(policy =>
                         policy.CreateNotification &&
                         string.Equals(
                             policy.RecipientStrategyCode,
                             ExecutionRecipientStrategyCodes.WorkflowRole,
                             StringComparison.OrdinalIgnoreCase)))
            {
                AddRole(
                    roleCodes,
                    policy.RecipientParameter);
            }
        }

        foreach (var topic in topics)
        {
            var update = new ExecutionRealtimeUpdate
            {
                EventId = eventData.EventId,
                CorrelationId =
                    eventData.CorrelationId,
                EventType = eventData.EventType,
                Topic = topic,
                ProjectCode =
                    eventData.ProjectCode,
                TaskId = eventData.TaskId,
                RequestNo = eventData.RequestNo,
                OccurredAtUtc =
                    eventData.OccurredAtUtc
            };

            if (!string.IsNullOrWhiteSpace(
                    eventData.ProjectCode))
            {
                await _hub.Clients
                    .Group(
                        ExecutionRealtimeGroupNames.Project(
                            eventData.DatabaseCode,
                            eventData.ProjectCode))
                    .SendAsync(
                        ExecutionRealtimeEventNames
                            .ReceiveUpdate,
                        update,
                        cancellationToken);
            }

            foreach (var role in roleCodes)
            {
                await _hub.Clients
                    .Group(
                        ExecutionRealtimeGroupNames
                            .WorkflowRole(
                                eventData.DatabaseCode,
                                role))
                    .SendAsync(
                        ExecutionRealtimeEventNames
                            .ReceiveUpdate,
                        update,
                        cancellationToken);
            }
        }
    }
    public Task PublishNotificationCreatedAsync(
        string databaseCode,
        string resourceId,
        string notificationId,
        Guid eventId,
        Guid correlationId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            resourceId);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            notificationId);

        var update = new ExecutionRealtimeUpdate
        {
            EventId = eventId,
            CorrelationId = correlationId,
            EventType =
                ExecutionRealtimeEventNames
                    .ExecutionNotificationCreated,
            Topic =
                ExecutionRealtimeEventNames
                    .ExecutionNotificationCreated,
            NotificationId = notificationId.Trim(),
            OccurredAtUtc = DateTime.UtcNow
        };

        return _hub.Clients
            .Group(
                ExecutionRealtimeGroupNames.Resource(
                    databaseCode,
                    resourceId))
            .SendAsync(
                ExecutionRealtimeEventNames.ReceiveUpdate,
                update,
                cancellationToken);
    }

    private static void AddRole(
        ISet<string> roleCodes,
        string? roleCode)
    {
        if (!string.IsNullOrWhiteSpace(roleCode) &&
            !roleCode.StartsWith(
                "__CONFIGURE",
                StringComparison.OrdinalIgnoreCase))
        {
            roleCodes.Add(roleCode.Trim());
        }
    }
}

public sealed class ExecutionRealtimeClient: IExecutionRealtimeClient
{
    private readonly NavigationManager _navigation;
    private readonly ICurrentUserService _currentUserService;
    private readonly ILogger<ExecutionRealtimeClient> _logger;
    private readonly SemaphoreSlim _startGate = new(1, 1);
    private readonly object _subscriptionLock = new();

    private readonly HashSet<string> _projectSubscriptions =
        new(StringComparer.OrdinalIgnoreCase);

    private HubConnection? _connection;
    private bool _joinWorkflowRole;
    private bool _joinCurrentResource;
    private bool _disposed;

    public ExecutionRealtimeClient(
        NavigationManager navigation,
        ICurrentUserService currentUserService,
        ILogger<ExecutionRealtimeClient> logger)
    {
        _navigation = navigation
            ?? throw new ArgumentNullException(nameof(navigation));

        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(
                nameof(currentUserService));

        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public event Func<ExecutionRealtimeUpdate, Task>?
        UpdateReceived;

    public async Task StartAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await _startGate.WaitAsync(cancellationToken);

        try
        {
            if (_connection?.State ==
                HubConnectionState.Connected)
            {
                return;
            }

            if (_connection is null)
            {
                var currentUser =
                    await _currentUserService
                        .GetCurrentUserAsync(
                            cancellationToken);

                if (!currentUser.IsAuthenticated)
                {
                    throw new UnauthorizedAccessException(
                        "The current user is not " +
                        "authenticated.");
                }

                if (string.IsNullOrWhiteSpace(
                        currentUser.Token))
                {
                    throw new InvalidOperationException(
                        "The authenticated user does not " +
                        "have the token claim required for " +
                        "the execution real-time connection.");
                }

                _connection =
                    new HubConnectionBuilder()
                        .WithUrl(
                            _navigation.ToAbsoluteUri(
                                "/execution-realtime-hub"),
                            options =>
                            {
                                if (!string.IsNullOrWhiteSpace(
                                        currentUser.Token))
                                {
                                    options.AccessTokenProvider =
                                        async () =>
                                        {
                                            var refreshedUser =
                                                await _currentUserService
                                                    .GetCurrentUserAsync();

                                            return string.IsNullOrWhiteSpace(
                                                refreshedUser.Token)
                                                ? null
                                                : refreshedUser.Token;
                                        };
                                }
                            })
                        .WithAutomaticReconnect(
                            [
                                TimeSpan.Zero,
                                TimeSpan.FromSeconds(2),
                                TimeSpan.FromSeconds(5),
                                TimeSpan.FromSeconds(10),
                                TimeSpan.FromSeconds(30)
                            ])
                        .Build();

                _connection.On<ExecutionRealtimeUpdate>(
                    ExecutionRealtimeEventNames.ReceiveUpdate,
                    DispatchUpdateAsync);

                _connection.Reconnected +=
                    async _ =>
                    {
                        try
                        {
                            await RejoinSubscriptionsAsync(
                                CancellationToken.None);
                        }
                        catch (Exception ex)
                        {
                            _logger.LogError(
                                ex,
                                "Failed to restore execution " +
                                "real-time subscriptions after " +
                                "reconnection.");
                        }
                    };
            }

            if (_connection.State ==
                HubConnectionState.Disconnected)
            {
                await _connection.StartAsync(
                    cancellationToken);
            }
        }
        finally
        {
            _startGate.Release();
        }
    }

    public async Task JoinProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(
            projectCode);

        var normalized = projectCode.Trim();

        await StartAsync(cancellationToken);

        await RequireConnectedAsync(
            cancellationToken);

        await _connection!.InvokeAsync(
            "JoinProjectAsync",
            normalized,
            cancellationToken);

        lock (_subscriptionLock)
        {
            _projectSubscriptions.Add(normalized);
        }
    }

    public async Task LeaveProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();
        ArgumentException.ThrowIfNullOrWhiteSpace(
            projectCode);

        var normalized = projectCode.Trim();

        lock (_subscriptionLock)
        {
            _projectSubscriptions.Remove(normalized);
        }

        if (_connection?.State !=
            HubConnectionState.Connected)
        {
            return;
        }

        await _connection.InvokeAsync(
            "LeaveProjectAsync",
            normalized,
            cancellationToken);
    }

    public async Task JoinCurrentWorkflowRoleAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await StartAsync(cancellationToken);

        await RequireConnectedAsync(
            cancellationToken);

        await _connection!.InvokeAsync(
            "JoinCurrentWorkflowRoleAsync",
            cancellationToken);

        lock (_subscriptionLock)
        {
            _joinWorkflowRole = true;
        }
    }

    public async Task JoinCurrentResourceAsync(CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        await StartAsync(cancellationToken);

        await RequireConnectedAsync(
            cancellationToken);

        await _connection!.InvokeAsync(
            "JoinCurrentResourceAsync",
            cancellationToken);

        lock (_subscriptionLock)
        {
            _joinCurrentResource = true;
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_connection is not null)
        {
            _connection.Remove(
                ExecutionRealtimeEventNames.ReceiveUpdate);

            await _connection.DisposeAsync();
        }

        _startGate.Dispose();
    }

    private async Task RejoinSubscriptionsAsync(
        CancellationToken cancellationToken)
    {
        if (_disposed ||
            _connection?.State !=
            HubConnectionState.Connected)
        {
            return;
        }

        string[] projects;
        bool joinWorkflowRole;
        bool joinCurrentResource;

        lock (_subscriptionLock)
        {
            projects = _projectSubscriptions.ToArray();
            joinWorkflowRole = _joinWorkflowRole;
            joinCurrentResource = _joinCurrentResource;
        }

        foreach (var projectCode in projects)
        {
            await _connection.InvokeAsync(
                "JoinProjectAsync",
                projectCode,
                cancellationToken);
        }

        if (joinWorkflowRole)
        {
            await _connection.InvokeAsync(
                "JoinCurrentWorkflowRoleAsync",
                cancellationToken);
        }

        if (joinCurrentResource)
        {
            await _connection.InvokeAsync(
                "JoinCurrentResourceAsync",
                cancellationToken);
        }
    }

    private async Task RequireConnectedAsync(
        CancellationToken cancellationToken)
    {
        if (_connection?.State ==
            HubConnectionState.Connected)
        {
            return;
        }

        // Automatic reconnect may be active. Wait a bounded period
        // rather than invoking a hub method on a disconnected client.
        var timeoutAt = DateTime.UtcNow.AddSeconds(30);

        while (DateTime.UtcNow < timeoutAt)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (_connection?.State ==
                HubConnectionState.Connected)
            {
                return;
            }

            await Task.Delay(
                250,
                cancellationToken);
        }

        throw new InvalidOperationException(
            "The execution real-time connection " +
            "could not be established.");
    }

    private async Task DispatchUpdateAsync(
        ExecutionRealtimeUpdate update)
    {
        var handlers = UpdateReceived;

        if (handlers is null)
            return;

        foreach (var handler in handlers
                     .GetInvocationList()
                     .Cast<
                         Func<
                             ExecutionRealtimeUpdate,
                             Task>>())
        {
            await handler(update);
        }
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}

