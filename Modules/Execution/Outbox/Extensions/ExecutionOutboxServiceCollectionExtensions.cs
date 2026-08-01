using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Jobs;
using SmartHouse.Modules.Execution.Outbox.Options;
using SmartHouse.Modules.Execution.Outbox.Repositories;
using SmartHouse.Modules.Execution.Outbox.Security;
using SmartHouse.Modules.Execution.Outbox.Services;

namespace SmartHouse.Modules.Execution.Outbox.Extensions;

public static class ExecutionOutboxServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionOutbox(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ExecutionOutboxOptions>()
            .Bind(
                configuration.GetSection(
                    ExecutionOutboxOptions.SectionName))
            .Validate(
                options => options.BatchSize is >= 1 and <= 500,
                "ExecutionOutbox:BatchSize must be between 1 and 500.")
            .Validate(
                options => options.MaxBatchesPerRun is >= 1 and <= 100,
                "ExecutionOutbox:MaxBatchesPerRun must be between 1 and 100.")
            .Validate(
                options =>
                    options.DispatcherLeaseSeconds >
                    options.HeartbeatSeconds &&
                    options.EventLeaseSeconds >
                    options.HeartbeatSeconds,
                "Outbox leases must be longer than the heartbeat interval.")
            .Validate(
                options => options.MaxAttempts >= 1,
                "ExecutionOutbox:MaxAttempts must be at least 1.")
            .Validate(
                options => options.HandlerLeaseSeconds > options.HeartbeatSeconds,
                "ExecutionOutbox:HandlerLeaseSeconds must be longer than HeartbeatSeconds.")
            .Validate(
                options => options.DispatcherLeaseSeconds >= options.EventLeaseSeconds,
                "ExecutionOutbox:DispatcherLeaseSeconds must be greater than or equal to EventLeaseSeconds.")
            .Validate(
                options => options.RetryJitterRatio is >= 0d and <= 0.95d,
                "ExecutionOutbox:RetryJitterRatio must be between 0 and 0.95.")
            .Validate(
                options => options.NoHandlerRetrySeconds >= 1,
                "ExecutionOutbox:NoHandlerRetrySeconds must be at least 1.")
            .Validate(
                options =>
                    options.BaseRetrySeconds >= 1 &&
                    options.MaximumRetrySeconds >=
                    options.BaseRetrySeconds,
                "Execution outbox retry intervals are invalid.")
            .ValidateOnStart();

        services
            .AddOptions<HangfireDashboardSecurityOptions>()
            .Bind(
                configuration.GetSection(
                    HangfireDashboardSecurityOptions
                        .SectionName));

        services.AddSingleton<
            IConfiguredDatabaseCatalog,
            ConfiguredDatabaseCatalog>();

        services.AddSingleton<
            IExecutionOutboxRetryPolicy,
            ExecutionOutboxRetryPolicy>();

        services.AddScoped<
            IExecutionOutboxRepository,
            ExecutionOutboxRepository>();

        services.AddScoped<
            IExecutionEventRouter,
            ExecutionEventRouter>();

        services.AddScoped<
            IExecutionOutboxDispatcher,
            ExecutionOutboxDispatcher>();

        services.AddScoped<
            IExecutionOutboxJob,
            ExecutionOutboxJob>();

        services.AddSingleton<
            SmartHouseHangfireDashboardAuthorizationFilter>();

        services.AddHostedService<
            ExecutionOutboxRecurringJobRegistrationService>();

        return services;
    }
}
