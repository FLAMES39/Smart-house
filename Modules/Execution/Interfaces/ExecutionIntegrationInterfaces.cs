using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Outbox.Models;
using System.Security.Claims;

namespace SmartHouse.Modules.Execution.Integration.Interfaces;

public interface IExecutionEventDataParser
{
    Task<ExecutionEventData> ParseAsync(
        ExecutionEventEnvelope envelope,
        CancellationToken cancellationToken = default);
}

public interface IExecutionIntegrationRepository
{
    Task<ExecutionEventData> EnrichEventDataAsync(
        string databaseCode,
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default);

    Task<ExecutionIdentityContext> ResolveIdentityAsync(
        string databaseCode,
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionNotificationPolicy>> GetPoliciesAsync(
        string databaseCode,
        string companyCode,
        string eventType,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetTaskAssignedResourcesAsync(
            string databaseCode,
            string projectCode,
            int taskId,
            CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetProjectResourcesAsync(
            string databaseCode,
            string projectCode,
            CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionNotificationRecipient>>
        GetWorkflowRoleResourcesAsync(
            string databaseCode,
            string roleCode,
            string? appCode,
            CancellationToken cancellationToken = default);

    Task<ExecutionNotificationRecipient?> GetResourceByIdAsync(
        string databaseCode,
        string resourceId,
        CancellationToken cancellationToken = default);

    Task<ExecutionNotificationRecipient?> GetResourceForUserAsync(
        string databaseCode,
        string userId,
        string? projectCode = null,
        CancellationToken cancellationToken = default);

    Task<string?> GetReopenRequesterUserIdAsync(
        string databaseCode,
        string requestNo,
        CancellationToken cancellationToken = default);

    Task<string?> GetVerificationSubmitterUserIdAsync(
        string databaseCode,
        string projectCode,
        int taskId,
        CancellationToken cancellationToken = default);

    Task<ExecutionNotificationPlan?> GetNotificationPlanAsync(
        string databaseCode,
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<ExecutionNotificationPlan> GetOrCreateNotificationPlanAsync(
        string databaseCode,
        Guid eventId,
        string companyCode,
        string proposedPlanJson,
        CancellationToken cancellationToken = default);

    Task MarkNotificationPlanCompletedAsync(
        string databaseCode,
        Guid eventId,
        CancellationToken cancellationToken = default);

    Task<ExecutionNotificationDispatchRecord> EnsureNotificationAsync(
        string databaseCode,
        ExecutionNotificationMaterializationRequest request,
        CancellationToken cancellationToken = default);

    Task MarkDispatchQueuedAsync(
        string databaseCode,
        string notificationId,
        string jobId,
        CancellationToken cancellationToken = default);

    Task<ExecutionNotificationDeliveryBundle?> GetDeliveryBundleAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        CancellationToken cancellationToken = default);

    Task<ExecutionDeliveryLease> TryAcquireDeliveryAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        string providerCode,
        string workerId,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task<bool> RenewDeliveryLeaseAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        Guid lockToken,
        TimeSpan leaseDuration,
        CancellationToken cancellationToken = default);

    Task MarkDeliveryResultAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        Guid lockToken,
        string status,
        string? errorCode,
        string? error,
        CancellationToken cancellationToken = default);

    Task UpdateLegacyNotificationStatusAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string providerCode,
        bool delivered,
        CancellationToken cancellationToken = default);

    Task CompleteDispatchWhenTerminalAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        CancellationToken cancellationToken = default);

    Task<bool> UserCanAccessProjectAsync(
        string databaseCode,
        string userId,
        string projectCode,
        CancellationToken cancellationToken = default);

    Task<string?> GetUserWorkflowRoleAsync(
        string databaseCode,
        string userId,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<ExecutionIntegrationValidationIssue>>
        ValidateConfigurationAsync(
            string databaseCode,
            CancellationToken cancellationToken = default);
}

public interface IExecutionNotificationPolicyProvider
{
    Task<IReadOnlyList<ExecutionNotificationPolicy>> ResolveAsync(
        ExecutionEventData eventData,
        ExecutionIdentityContext identity,
        CancellationToken cancellationToken = default);
}

public interface IExecutionNotificationRecipientResolver
{
    Task<IReadOnlyList<ExecutionNotificationRecipient>> ResolveAsync(
        ExecutionEventData eventData,
        ExecutionIdentityContext identity,
        ExecutionNotificationPolicy policy,
        CancellationToken cancellationToken = default);
}

public interface IExecutionNotificationTemplateRenderer
{
    RenderedExecutionNotification Render(
        ExecutionEventData eventData,
        ExecutionIdentityContext identity,
        ExecutionNotificationRecipient recipient,
        ExecutionNotificationPolicy policy);
}

public interface ISystemExecutionNotificationService
{
    Task HandleAsync(
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default);
}

public interface IExecutionNotificationJobQueue
{
    string Enqueue(
        string databaseCode,
        string notificationId,
        string resourceId);
}

public interface IExecutionNotificationDeliveryJob
{
    Task DeliverAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        CancellationToken cancellationToken = default);
}

public interface IExecutionRealtimePublisher
{
    Task PublishAsync(
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default);

    Task PublishNotificationCreatedAsync(
        string databaseCode,
        string resourceId,
        string notificationId,
        Guid eventId,
        Guid correlationId,
        CancellationToken cancellationToken = default);
}

public interface IExecutionRealtimeAuthorizationService
{
    Task<(bool Allowed, string DatabaseCode)> AuthorizeProjectAsync(
        ClaimsPrincipal user,
        string projectCode,
        CancellationToken cancellationToken = default);

    Task<(bool Allowed, string DatabaseCode, string RoleCode)>
        AuthorizeCurrentWorkflowRoleAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);

    Task<(bool Allowed, string DatabaseCode, string ResourceId)>
        AuthorizeCurrentResourceAsync(
            ClaimsPrincipal user,
            CancellationToken cancellationToken = default);
}

public interface IExecutionRealtimeClient : IAsyncDisposable
{
    event Func<ExecutionRealtimeUpdate, Task>? UpdateReceived;

    Task StartAsync(CancellationToken cancellationToken = default);

    Task JoinProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default);

    Task LeaveProjectAsync(
        string projectCode,
        CancellationToken cancellationToken = default);

    Task JoinCurrentWorkflowRoleAsync(
        CancellationToken cancellationToken = default);

    Task JoinCurrentResourceAsync(
        CancellationToken cancellationToken = default);
}
