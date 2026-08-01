using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Models;

namespace SmartHouse.Modules.Execution.Integration.Handlers;

public sealed class ExecutionRealtimeEventHandler
    : IExecutionEventHandler
{
    private readonly IExecutionEventDataParser _parser;
    private readonly IExecutionRealtimePublisher _publisher;
    private readonly ExecutionIntegrationOptions _options;

    public ExecutionRealtimeEventHandler(
        IExecutionEventDataParser parser,
        IExecutionRealtimePublisher publisher,
        IOptions<ExecutionIntegrationOptions> options)
    {
        _parser = parser;
        _publisher = publisher;
        _options = options.Value;
    }

    public string HandlerName =>
        "ExecutionRealtime.v1";

    public int Order => 100;

    public bool CanHandle(string eventType)
    {
        return ExecutionEventCatalog.KnownEventTypes
            .Contains(eventType);
    }

    public async Task HandleAsync(
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken = default)
    {
        if (!_options.EnableRealtime)
            return;

        var eventData =
            await _parser.ParseAsync(
                envelope,
                cancellationToken);

        await _publisher.PublishAsync(
            eventData,
            cancellationToken);
    }
}

public sealed class ExecutionNotificationEventHandler
    : IExecutionEventHandler
{
    private readonly IExecutionEventDataParser _parser;
    private readonly ISystemExecutionNotificationService
        _notifications;
    private readonly ExecutionIntegrationOptions _options;

    public ExecutionNotificationEventHandler(
        IExecutionEventDataParser parser,
        ISystemExecutionNotificationService notifications,
        IOptions<ExecutionIntegrationOptions> options)
    {
        _parser = parser;
        _notifications = notifications;
        _options = options.Value;
    }

    public string HandlerName =>
        "ExecutionNotifications.v1";

    public int Order => 200;

    public bool CanHandle(string eventType)
    {
        return ExecutionEventCatalog.KnownEventTypes
            .Contains(eventType);
    }

    public async Task HandleAsync(
        ExecutionEventEnvelope envelope,
        ExecutionEventContext context,
        CancellationToken cancellationToken = default)
    {
        if (!_options.EnableNotifications)
            return;

        var eventData =
            await _parser.ParseAsync(
                envelope,
                cancellationToken);

        await _notifications.HandleAsync(
            eventData,
            cancellationToken);
    }
}
