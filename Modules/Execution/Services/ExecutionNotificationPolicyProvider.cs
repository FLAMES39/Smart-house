using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Execution.Outbox.Exceptions;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionNotificationPolicyProvider
    : IExecutionNotificationPolicyProvider
{
    private readonly IExecutionIntegrationRepository _repository;
    private readonly ExecutionIntegrationOptions _options;

    public ExecutionNotificationPolicyProvider(
        IExecutionIntegrationRepository repository,
        IOptions<ExecutionIntegrationOptions> options)
    {
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));

        _options = options.Value
            ?? throw new ArgumentNullException(nameof(options));
    }

    public async Task<IReadOnlyList<ExecutionNotificationPolicy>>ResolveAsync(
            ExecutionEventData eventData,
            ExecutionIdentityContext identity,
            CancellationToken cancellationToken = default)
    {
        var policies = await _repository.GetPoliciesAsync(
            eventData.DatabaseCode,
            identity.CompanyCode,
            eventData.EventType,
            cancellationToken);

        if (policies.Count == 0 &&
            _options.FailWhenPolicyMissing)
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes.PolicyNotConfigured,
                $"No active notification policy exists for " +
                $"event '{eventData.EventType}' and company " +
                $"'{identity.CompanyCode}'.");
        }

        foreach (var policy in policies.Where(
                     item => item.CreateNotification))
        {
            Validate(policy);
        }

        return policies;
    }

    private static void Validate(
        ExecutionNotificationPolicy policy)
    {
        if (string.IsNullOrWhiteSpace(
                policy.CategoryCode) ||
            string.IsNullOrWhiteSpace(
                policy.TargetScopeCode))
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes.PolicyInvalid,
                $"Policy '{policy.PolicyCode}' requires an " +
                "active category and resource target scope.");
        }

        if (policy.Channels.Count == 0 ||
            policy.Channels.Any(channel =>
                string.IsNullOrWhiteSpace(
                    channel.ProviderCode) ||
                !IsSupportedProvider(
                    channel.ProviderCode)))
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes.PolicyInvalid,
                $"Policy '{policy.PolicyCode}' has no valid " +
                "supported channel-provider mapping.");
        }

        if (!ExecutionRecipientStrategyCodes.All.Contains(
                policy.RecipientStrategyCode))
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes.PolicyInvalid,
                $"Policy '{policy.PolicyCode}' uses unsupported " +
                $"recipient strategy " +
                $"'{policy.RecipientStrategyCode}'.");
        }

        if (ExecutionRecipientStrategyCodes.RequiresParameter(
                policy.RecipientStrategyCode) &&
            (string.IsNullOrWhiteSpace(
                 policy.RecipientParameter) ||
             policy.RecipientParameter.StartsWith(
                 "__CONFIGURE",
                 StringComparison.OrdinalIgnoreCase)))
        {
            throw new ExecutionEventTransientException(
                ExecutionIntegrationErrorCodes.PolicyInvalid,
                $"Policy '{policy.PolicyCode}' requires a " +
                "configured recipientparameter.");
        }
    }

    private static bool IsSupportedProvider(
        string providerCode)
    {
        return string.Equals(
                   providerCode,
                   ExecutionChannelProviderCodes.System,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   providerCode,
                   ExecutionChannelProviderCodes.Email,
                   StringComparison.OrdinalIgnoreCase) ||
               string.Equals(
                   providerCode,
                   ExecutionChannelProviderCodes.Sms,
                   StringComparison.OrdinalIgnoreCase);
    }
}
