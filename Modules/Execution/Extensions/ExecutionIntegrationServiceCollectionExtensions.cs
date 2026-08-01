using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Integration.Handlers;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Jobs;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Execution.Integration.Repositories;
using SmartHouse.Modules.Execution.Integration.Services;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Integration.Extensions;

public static class ExecutionIntegrationServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionIntegration(this IServiceCollection services,IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ExecutionIntegrationOptions>()
            .Bind(
                configuration.GetSection(
                    ExecutionIntegrationOptions
                        .SectionName))
            .Validate(
                options =>
                    options.DeliveryLeaseSeconds >= 30,
                "Delivery lease must be at least " +
                "30 seconds.")
            .Validate(
                options =>
                    options.MaximumDeliveryAttempts is >= 1 and <= 11,
                "Maximum delivery attempts must be " +
                "between 1 and 11 so the configured " +
                "limit is reachable within Hangfire's " +
                "delivery retry schedule.")
            .Validate(
                options =>
                    !string.IsNullOrWhiteSpace(
                        options.SystemActor),
                "ExecutionIntegration:SystemActor " +
                "is required.")
            .ValidateOnStart();

        services.AddScoped<
            IExecutionIntegrationRepository,
            ExecutionIntegrationRepository>();

        services.AddScoped<
            IExecutionEventDataParser,
            ExecutionEventDataParser>();

        services.AddScoped<
            IExecutionNotificationPolicyProvider,
            ExecutionNotificationPolicyProvider>();

        services.AddScoped<
            IExecutionNotificationRecipientResolver,
            ExecutionNotificationRecipientResolver>();

        services.AddScoped<
            IExecutionNotificationTemplateRenderer,
            ExecutionNotificationTemplateRenderer>();

        services.AddScoped<
            ISystemExecutionNotificationService,
            SystemExecutionNotificationService>();

        services.AddScoped<
            IExecutionNotificationJobQueue,
            ExecutionNotificationJobQueue>();

        services.AddScoped<
            IExecutionNotificationDeliveryJob,
            ExecutionNotificationDeliveryJob>();

        services.AddScoped<
            IExecutionRealtimeAuthorizationService,
            ExecutionRealtimeAuthorizationService>();

        services.AddScoped<
            IExecutionRealtimePublisher,
            ExecutionRealtimePublisher>();

        // One client per Blazor circuit. Components subscribe and
        // unsubscribe from the event; the circuit disposes the client.
        services.AddScoped<
            IExecutionRealtimeClient,
            ExecutionRealtimeClient>();

        // The Stage 7 router receives every registered handler.
        services.AddScoped<
            IExecutionEventHandler,
            ExecutionRealtimeEventHandler>();

        services.AddScoped<
            IExecutionEventHandler,
            ExecutionNotificationEventHandler>();

        // Register Stage 8 before Stage 7 recurring-job registration
        // in Program.cs so readiness validation runs first.
        services.AddHostedService<
            ExecutionIntegrationReadinessValidator>();

        return services;
    }
}
