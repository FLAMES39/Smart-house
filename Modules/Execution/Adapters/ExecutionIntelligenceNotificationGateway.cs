using SmartHouse.Modules.Execution.Intelligence.Integration;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class ExecutionIntelligenceNotificationGateway : IExecutionIntelligenceNotificationGateway
{
    private readonly ISystemExecutionNotificationService _notifications;
    public ExecutionIntelligenceNotificationGateway(ISystemExecutionNotificationService notifications) =>
        _notifications = notifications ?? throw new ArgumentNullException(nameof(notifications));

    public Task NotifyAsync(string databaseCode, string notificationCode, string projectCode, string? taskId, object payload, CancellationToken cancellationToken = default)
    {
        int? parsedTaskId = int.TryParse(taskId, out var value) ? value : null;
        return _notifications.HandleAsync(new ExecutionEventData
        {
            EventId = Guid.NewGuid(), CorrelationId = Guid.NewGuid(), DatabaseCode = databaseCode,
            EventType = notificationCode, ProjectCode = projectCode, TaskId = parsedTaskId,
            OccurredAtUtc = DateTime.UtcNow
        }, cancellationToken);
    }
}
