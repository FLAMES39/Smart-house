using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Execution.Outbox.Exceptions;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class SystemExecutionNotificationService
    : ISystemExecutionNotificationService
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IExecutionIntegrationRepository _repository;
    private readonly IExecutionNotificationPolicyProvider
        _policyProvider;
    private readonly IExecutionNotificationRecipientResolver
        _recipientResolver;
    private readonly IExecutionNotificationTemplateRenderer
        _renderer;
    private readonly IExecutionNotificationJobQueue _jobQueue;
    private readonly IExecutionRealtimePublisher _realtimePublisher;
    private readonly ExecutionIntegrationOptions _options;
    private readonly ILogger<
        SystemExecutionNotificationService> _logger;

    public SystemExecutionNotificationService(
        IExecutionIntegrationRepository repository,
        IExecutionNotificationPolicyProvider policyProvider,
        IExecutionNotificationRecipientResolver recipientResolver,
        IExecutionNotificationTemplateRenderer renderer,
        IExecutionNotificationJobQueue jobQueue,
        IExecutionRealtimePublisher realtimePublisher,
        IOptions<ExecutionIntegrationOptions> options,
        ILogger<SystemExecutionNotificationService> logger)
    {
        _repository = repository;
        _policyProvider = policyProvider;
        _recipientResolver = recipientResolver;
        _renderer = renderer;
        _jobQueue = jobQueue;
        _realtimePublisher = realtimePublisher;
        _options = options.Value;
        _logger = logger;
    }

    public async Task HandleAsync(
        ExecutionEventData eventData,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(eventData);

        if (!_options.EnableNotifications)
            return;

        var identity = await _repository.ResolveIdentityAsync(
            eventData.DatabaseCode,
            eventData,
            cancellationToken);

        var enrichedEvent = eventData with
        {
            ActorName = identity.DisplayName
        };

        var frozenPlan =
            await _repository.GetNotificationPlanAsync(
                enrichedEvent.DatabaseCode,
                enrichedEvent.EventId,
                cancellationToken);

        if (frozenPlan is null)
        {
            var proposedPlan = await BuildPlanAsync(
                enrichedEvent,
                identity,
                cancellationToken);

            // The first successfully persisted plan freezes policy versions,
            // recipients, channels, event metadata and rendered content.
            frozenPlan =
                await _repository.GetOrCreateNotificationPlanAsync(
                    enrichedEvent.DatabaseCode,
                    enrichedEvent.EventId,
                    identity.CompanyCode,
                    JsonSerializer.Serialize(
                        proposedPlan,
                        JsonOptions),
                    cancellationToken);
        }

        var frozenEvent =
            frozenPlan.Event.EventId == frozenPlan.EventId
                ? frozenPlan.Event
                : enrichedEvent;

        foreach (var item in frozenPlan.Items)
        {
            cancellationToken.ThrowIfCancellationRequested();

            var snapshot = item.Snapshot;

            var policy = new ExecutionNotificationPolicy
            {
                PolicyId = snapshot.PolicyId,
                PolicyCode = snapshot.PolicyCode,
                PolicyVersion = snapshot.PolicyVersion,
                CompanyCode = snapshot.CompanyCode,
                EventType = snapshot.EventType,
                CategoryCode = snapshot.CategoryCode,
                TargetScopeCode =
                    snapshot.TargetScopeCode,
                RecipientStrategyCode =
                    snapshot.RecipientStrategyCode,
                RecipientParameter =
                    snapshot.RecipientParameter,
                CreateNotification = true,
                IsActive = true,
                Channels = snapshot.Channels
            };

            var materialization =
                new ExecutionNotificationMaterializationRequest
                {
                    Event = frozenEvent,
                    Identity = identity with
                    {
                        CompanyCode =
                            frozenPlan.CompanyCode
                    },
                    Policy = policy,
                    Recipient = snapshot.Recipient,
                    Content = snapshot.Content,
                    NotificationId =
                        item.NotificationId,
                    PolicySnapshotJson =
                        JsonSerializer.Serialize(
                            snapshot,
                            JsonOptions),
                    SystemActor =
                        _options.SystemActor
                };

            var dispatch =
                await _repository.EnsureNotificationAsync(
                    enrichedEvent.DatabaseCode,
                    materialization,
                    cancellationToken);

            var hasSystem =
                snapshot.Channels.Any(channel =>
                    string.Equals(
                        channel.ProviderCode,
                        ExecutionChannelProviderCodes.System,
                        StringComparison.OrdinalIgnoreCase));

            if (hasSystem)
            {
                await _realtimePublisher
                    .PublishNotificationCreatedAsync(
                        frozenEvent.DatabaseCode,
                        snapshot.Recipient.ResourceId,
                        dispatch.NotificationId,
                        frozenEvent.EventId,
                        frozenEvent.CorrelationId,
                        cancellationToken);
            }

            var hasExternal =
                snapshot.Channels.Any(channel =>
                    string.Equals(
                        channel.ProviderCode,
                        ExecutionChannelProviderCodes.Email,
                        StringComparison.OrdinalIgnoreCase) ||
                    string.Equals(
                        channel.ProviderCode,
                        ExecutionChannelProviderCodes.Sms,
                        StringComparison.OrdinalIgnoreCase));

            if (hasExternal &&
                !string.Equals(
                    dispatch.DispatchStatus,
                    "Queued",
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    dispatch.DispatchStatus,
                    "Completed",
                    StringComparison.OrdinalIgnoreCase) &&
                !string.Equals(
                    dispatch.DispatchStatus,
                    "Failed",
                    StringComparison.OrdinalIgnoreCase))
            {
                var jobId = _jobQueue.Enqueue(
                    frozenEvent.DatabaseCode,
                    dispatch.NotificationId,
                    snapshot.Recipient.ResourceId);

                await _repository.MarkDispatchQueuedAsync(
                    frozenEvent.DatabaseCode,
                    dispatch.NotificationId,
                    jobId,
                    cancellationToken);
            }
            else if (!hasExternal)
            {
                await _repository
                    .CompleteDispatchWhenTerminalAsync(
                        enrichedEvent.DatabaseCode,
                        dispatch.NotificationId,
                        snapshot.Recipient.ResourceId,
                        cancellationToken);
            }

            _logger.LogInformation(
                "Execution notification materialized. " +
                "DatabaseCode: {DatabaseCode}, " +
                "EventId: {EventId}, Policy: {Policy}, " +
                "ResourceId: {ResourceId}, " +
                "NotificationId: {NotificationId}, " +
                "DispatchId: {DispatchId}",
                enrichedEvent.DatabaseCode,
                enrichedEvent.EventId,
                snapshot.PolicyCode,
                snapshot.Recipient.ResourceId,
                dispatch.NotificationId,
                dispatch.DispatchId);
        }

        await _repository.MarkNotificationPlanCompletedAsync(
            enrichedEvent.DatabaseCode,
            enrichedEvent.EventId,
            cancellationToken);
    }

    private async Task<ExecutionNotificationPlan> BuildPlanAsync(
        ExecutionEventData eventData,
        ExecutionIdentityContext identity,
        CancellationToken cancellationToken)
    {
        var policies = await _policyProvider.ResolveAsync(
            eventData,
            identity,
            cancellationToken);

        var items =
            new List<ExecutionNotificationPlanItem>();

        foreach (var policy in policies)
        {
            cancellationToken.ThrowIfCancellationRequested();

            if (!policy.CreateNotification)
                continue;

            var recipients =
                await _recipientResolver.ResolveAsync(
                    eventData,
                    identity,
                    policy,
                    cancellationToken);

            if (recipients.Count == 0)
            {
                throw new ExecutionEventTransientException(
                    ExecutionIntegrationErrorCodes
                        .RecipientResolutionFailed,
                    $"Policy '{policy.PolicyCode}' resolved " +
                    $"no recipients for event " +
                    $"{eventData.EventId:D}.");
            }

            foreach (var recipient in recipients)
            {
                var content = _renderer.Render(
                    eventData,
                    identity,
                    recipient,
                    policy);

                var snapshot =
                    new ExecutionNotificationPolicySnapshot
                    {
                        PolicyId = policy.PolicyId,
                        PolicyCode = policy.PolicyCode,
                        PolicyVersion =
                            policy.PolicyVersion,
                        CompanyCode =
                            policy.CompanyCode,
                        EventType =
                            policy.EventType,
                        CategoryCode =
                            policy.CategoryCode!,
                        TargetScopeCode =
                            policy.TargetScopeCode!,
                        RecipientStrategyCode =
                            policy.RecipientStrategyCode,
                        RecipientParameter =
                            policy.RecipientParameter,
                        Channels = policy.Channels,
                        Recipient = recipient,
                        Content = content
                    };

                items.Add(
                    new ExecutionNotificationPlanItem
                    {
                        NotificationId =
                            CreateDeterministicNotificationId(
                                eventData.EventId,
                                policy.PolicyId,
                                recipient.ResourceId),
                        Snapshot = snapshot
                    });
            }
        }

        var duplicate = items
            .GroupBy(
                item => item.NotificationId,
                StringComparer.OrdinalIgnoreCase)
            .FirstOrDefault(group => group.Count() > 1);

        if (duplicate is not null)
        {
            throw new ExecutionEventPermanentException(
                ExecutionIntegrationErrorCodes.PolicyInvalid,
                $"Execution notification plan produced " +
                $"duplicate notification ID " +
                $"'{duplicate.Key}'.");
        }

        return new ExecutionNotificationPlan
        {
            EventId = eventData.EventId,
            CompanyCode =
                string.IsNullOrWhiteSpace(
                    identity.CompanyCode)
                    ? "*"
                    : identity.CompanyCode.Trim(),
            Event = eventData,
            Items = items
                .OrderBy(item =>
                    item.Snapshot.PolicyId)
                .ThenBy(item =>
                    item.Snapshot.Recipient.ResourceId,
                    StringComparer.OrdinalIgnoreCase)
                .ToArray()
        };
    }

    private static string
        CreateDeterministicNotificationId(
            Guid eventId,
            long policyId,
            string resourceId)
    {
        var source =
            $"{eventId:D}|{policyId}|" +
            $"{resourceId.Trim()}";

        var hash = SHA256.HashData(
            Encoding.UTF8.GetBytes(source));

        // 35 characters: EXN + 32 hex characters.
        return "EXN" +
               Convert.ToHexString(hash)[..32];
    }
}
