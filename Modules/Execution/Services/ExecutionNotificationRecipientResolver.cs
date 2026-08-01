using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Outbox.Exceptions;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionNotificationRecipientResolver
    : IExecutionNotificationRecipientResolver
{
    private readonly IExecutionIntegrationRepository _repository;

    public ExecutionNotificationRecipientResolver(
        IExecutionIntegrationRepository repository)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
    }

    public async Task<IReadOnlyList<ExecutionNotificationRecipient>>
        ResolveAsync(
            ExecutionEventData eventData,
            ExecutionIdentityContext identity,
            ExecutionNotificationPolicy policy,
            CancellationToken cancellationToken = default)
    {
        var strategy =
            policy.RecipientStrategyCode.Trim().ToUpperInvariant();

        IReadOnlyList<ExecutionNotificationRecipient> recipients =
            strategy switch
            {
                ExecutionRecipientStrategyCodes.None =>
                    Array.Empty<ExecutionNotificationRecipient>(),

                ExecutionRecipientStrategyCodes
                    .TaskAssignedResources =>
                    await TaskResourcesAsync(
                        eventData,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .ProjectResources =>
                    await _repository.GetProjectResourcesAsync(
                        eventData.DatabaseCode,
                        RequireProject(eventData),
                        cancellationToken),

                ExecutionRecipientStrategyCodes.ResourceId =>
                    await ResourceRecipientAsync(
                        eventData.DatabaseCode,
                        RequireParameter(policy),
                        cancellationToken),

                ExecutionRecipientStrategyCodes.UserId =>
                    await UserRecipientAsync(
                        eventData.DatabaseCode,
                        RequireParameter(policy),
                        eventData.ProjectCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes.EventActor =>
                    await UserRecipientAsync(
                        eventData.DatabaseCode,
                        identity.UserId,
                        eventData.ProjectCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes.EventRequester =>
                    await UserRecipientAsync(
                        eventData.DatabaseCode,
                        FirstNonEmpty(
                            eventData.RequestedByUserId,
                            identity.UserId),
                        eventData.ProjectCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .VerificationSubmitter =>
                    await VerificationSubmitterAsync(
                        eventData,
                        cancellationToken),

                ExecutionRecipientStrategyCodes.WorkflowRole =>
                    await WorkflowRoleAsync(
                        eventData,
                        identity,
                        policy.RecipientParameter,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .ReopenCurrentRole =>
                    await WorkflowRoleAsync(
                        eventData,
                        identity,
                        eventData.CurrentRoleCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .ReopenNextRole =>
                    await WorkflowRoleAsync(
                        eventData,
                        identity,
                        eventData.NextRoleCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .CompletionCurrentRole =>
                    await WorkflowRoleAsync(
                        eventData,
                        identity,
                        eventData.CurrentRoleCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .CompletionNextRole =>
                    await WorkflowRoleAsync(
                        eventData,
                        identity,
                        eventData.NextRoleCode,
                        cancellationToken),

                ExecutionRecipientStrategyCodes.ReopenRequester =>
                    await ReopenRequesterAsync(
                        eventData,
                        cancellationToken),

                ExecutionRecipientStrategyCodes
                    .TaskAssignedResourcesAndEventActor =>
                    Distinct(
                        (await TaskResourcesAsync(
                            eventData,
                            cancellationToken))
                        .Concat(
                            await UserRecipientAsync(
                                eventData.DatabaseCode,
                                identity.UserId,
                                eventData.ProjectCode,
                                cancellationToken))),

                ExecutionRecipientStrategyCodes
                    .TaskAssignedResourcesAndVerificationSubmitter =>
                    Distinct(
                        (await TaskResourcesAsync(
                            eventData,
                            cancellationToken))
                        .Concat(
                            await VerificationSubmitterAsync(
                                eventData,
                                cancellationToken))),

                ExecutionRecipientStrategyCodes
                    .TaskAssignedResourcesAndReopenRequester =>
                    Distinct(
                        (await TaskResourcesAsync(
                            eventData,
                            cancellationToken))
                        .Concat(
                            await ReopenRequesterAsync(
                                eventData,
                                cancellationToken))),

                _ => throw new ExecutionEventTransientException(
                    ExecutionIntegrationErrorCodes.PolicyInvalid,
                    $"Recipient strategy " +
                    $"'{policy.RecipientStrategyCode}' " +
                    "is not supported.")
            };

        return Distinct(recipients);
    }

    private Task<IReadOnlyList<ExecutionNotificationRecipient>>
        TaskResourcesAsync(
            ExecutionEventData eventData,
            CancellationToken cancellationToken)
    {
        if (!eventData.TaskId.HasValue)
        {
            return Task.FromResult<
                IReadOnlyList<ExecutionNotificationRecipient>>(
                Array.Empty<ExecutionNotificationRecipient>());
        }

        return _repository.GetTaskAssignedResourcesAsync(
            eventData.DatabaseCode,
            RequireProject(eventData),
            eventData.TaskId.Value,
            cancellationToken);
    }

    private async Task<
        IReadOnlyList<ExecutionNotificationRecipient>>
        VerificationSubmitterAsync(
            ExecutionEventData eventData,
            CancellationToken cancellationToken)
    {
        if (!eventData.TaskId.HasValue)
            return Array.Empty<ExecutionNotificationRecipient>();

        var userId = FirstNonEmpty(
            eventData.SubmittedByUserId,
            await _repository
                .GetVerificationSubmitterUserIdAsync(
                    eventData.DatabaseCode,
                    RequireProject(eventData),
                    eventData.TaskId.Value,
                    cancellationToken));

        return await UserRecipientAsync(
            eventData.DatabaseCode,
            userId,
            eventData.ProjectCode,
            cancellationToken);
    }

    private async Task<
        IReadOnlyList<ExecutionNotificationRecipient>>
        ReopenRequesterAsync(
            ExecutionEventData eventData,
            CancellationToken cancellationToken)
    {
        var userId = FirstNonEmpty(
            eventData.RequestedByUserId,
            string.IsNullOrWhiteSpace(eventData.RequestNo)
                ? null
                : await _repository
                    .GetReopenRequesterUserIdAsync(
                        eventData.DatabaseCode,
                        eventData.RequestNo,
                        cancellationToken));

        return await UserRecipientAsync(
            eventData.DatabaseCode,
            userId,
            eventData.ProjectCode,
            cancellationToken);
    }

    private Task<IReadOnlyList<ExecutionNotificationRecipient>>
        WorkflowRoleAsync(
            ExecutionEventData eventData,
            ExecutionIdentityContext identity,
            string? roleCode,
            CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(roleCode))
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes
                    .RecipientResolutionFailed,
                $"Event '{eventData.EventType}' does not " +
                "contain the workflow role required by " +
                "its policy.");
        }

        return _repository.GetWorkflowRoleResourcesAsync(
            eventData.DatabaseCode,
            roleCode.Trim(),
            identity.AppCode,
            cancellationToken);
    }

    private async Task<
        IReadOnlyList<ExecutionNotificationRecipient>>
        ResourceRecipientAsync(
            string databaseCode,
            string resourceId,
            CancellationToken cancellationToken)
    {
        var recipient =
            await _repository.GetResourceByIdAsync(
                databaseCode,
                resourceId,
                cancellationToken);

        return recipient is null
            ? Array.Empty<ExecutionNotificationRecipient>()
            : [recipient];
    }

    private async Task<
        IReadOnlyList<ExecutionNotificationRecipient>>
        UserRecipientAsync(
            string databaseCode,
            string? userId,
            string? projectCode,
            CancellationToken cancellationToken)
    {
        if (string.IsNullOrWhiteSpace(userId))
            return Array.Empty<ExecutionNotificationRecipient>();

        var recipient =
            await _repository.GetResourceForUserAsync(
                databaseCode,
                userId.Trim(),
                projectCode,
                cancellationToken);

        return recipient is null
            ? Array.Empty<ExecutionNotificationRecipient>()
            : [recipient];
    }

    private static string RequireParameter(
        ExecutionNotificationPolicy policy)
    {
        if (!string.IsNullOrWhiteSpace(
                policy.RecipientParameter))
        {
            return policy.RecipientParameter.Trim();
        }

        throw new ExecutionEventTransientException(
            ExecutionIntegrationErrorCodes.PolicyInvalid,
            $"Policy '{policy.PolicyCode}' requires " +
            "recipientparameter.");
    }

    private static string RequireProject(
        ExecutionEventData eventData)
    {
        if (!string.IsNullOrWhiteSpace(
                eventData.ProjectCode))
        {
            return eventData.ProjectCode;
        }

        throw new ExecutionEventPermanentException(
            ExecutionIntegrationErrorCodes.InvalidPayload,
            $"Event {eventData.EventId:D} does not " +
            "contain a project code.");
    }

    private static IReadOnlyList<
        ExecutionNotificationRecipient> Distinct(
            IEnumerable<ExecutionNotificationRecipient> recipients)
    {
        return recipients
            .Where(recipient =>
                !string.IsNullOrWhiteSpace(
                    recipient.ResourceId))
            .GroupBy(
                recipient => recipient.ResourceId,
                StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .ToArray();
    }

    private static string FirstNonEmpty(params string?[] values)
    {
        return values
            .FirstOrDefault(value =>
                !string.IsNullOrWhiteSpace(value))
            ?.Trim()
            ?? string.Empty;
    }
}
