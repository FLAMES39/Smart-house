using Hangfire;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Jobs;
using SmartHouse.Modules.Execution.Governance.Platform.Repositories;
using SmartHouse.Modules.Execution.Governance.Platform.Services;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Services;

namespace SmartHouse.Modules.Execution.Governance.Platform.Extensions;

public static class ExecutionGovernancePlatformExtensions
{
    public static IServiceCollection AddExecutionGovernancePlatform(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);
        services.AddScoped<IWorkflowIntegrityRepository,WorkflowIntegrityRepository>();
        services.AddScoped<IWorkflowIntegrityService,WorkflowIntegrityService>();
        services.AddScoped<IBusinessTimeCalculator,BusinessTimeCalculator>();
        services.AddScoped<IWorkflowSlaService,WorkflowSlaService>();
        services.AddScoped<IWorkflowDelegationService,WorkflowDelegationService>();
        services.AddScoped<IExecutionHealthService,ExecutionHealthService>();
        // Intelligence module
        services.AddScoped<IExecutionModelRegistryService,ExecutionModelRegistryService>();
        services.AddScoped<IExecutionGovernanceRecurringJob,ExecutionGovernanceRecurringJob>();
        services.AddHostedService<ExecutionGovernanceJobRegistrationService>();
        return services;
    }
}

internal sealed class ExecutionGovernanceJobRegistrationService : BackgroundService
{
    private const string RecurringJobId ="execution-governance-cycle";
    private const string CronExpression ="*/5 * * * *";
    private static readonly TimeSpan InitialDelay = TimeSpan.FromSeconds(10);
    private static readonly TimeSpan MinimumRetryDelay =TimeSpan.FromSeconds(15);
    private static readonly TimeSpan MaximumRetryDelay =TimeSpan.FromMinutes(5);
    private readonly IRecurringJobManager _recurringJobManager;
    private readonly ILogger<ExecutionGovernanceJobRegistrationService> _logger;
    public ExecutionGovernanceJobRegistrationService(
        IRecurringJobManager recurringJobManager,
        ILogger<ExecutionGovernanceJobRegistrationService> logger)
    {
        _recurringJobManager = recurringJobManager
            ?? throw new ArgumentNullException(
                nameof(recurringJobManager));

        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        try
        {
            await Task.Delay(
                InitialDelay,
                stoppingToken);
        }
        catch (OperationCanceledException)
            when (stoppingToken.IsCancellationRequested)
        {
            return;
        }

        var attemptNumber = 0;

        while (!stoppingToken.IsCancellationRequested)
        {
            attemptNumber++;

            try
            {
                RegisterRecurringJob();

                _logger.LogInformation(
                    "Execution governance recurring job registered. " +
                    "RecurringJobId: {RecurringJobId}, " +
                    "Cron: {Cron}, Queue: {Queue}, " +
                    "Attempt: {Attempt}",
                    RecurringJobId,
                    CronExpression,
                    "critical",
                    attemptNumber);

                /*
                 * Registration has succeeded. AddOrUpdate is persistent in
                 * Hangfire storage, so this registration service can finish.
                 */
                return;
            }
            catch (OperationCanceledException)
                when (stoppingToken.IsCancellationRequested)
            {
                return;
            }
            catch (Exception ex)
            {
                var retryDelay =
                    CalculateRetryDelay(attemptNumber);

                _logger.LogError(
                    ex,
                    "Execution governance recurring-job registration " +
                    "failed. The application will remain available and " +
                    "registration will be retried. " +
                    "RecurringJobId: {RecurringJobId}, " +
                    "Attempt: {Attempt}, RetryDelay: {RetryDelay}",
                    RecurringJobId,
                    attemptNumber,
                    retryDelay);

                try
                {
                    await Task.Delay(
                        retryDelay,
                        stoppingToken);
                }
                catch (OperationCanceledException)
                    when (stoppingToken.IsCancellationRequested)
                {
                    return;
                }
            }
        }
    }

    private void RegisterRecurringJob()
    {
        _recurringJobManager.AddOrUpdate<
            IExecutionGovernanceRecurringJob>(
            RecurringJobId,
            job => job.RunAsync(
                CancellationToken.None),
            CronExpression,
            new RecurringJobOptions
            {
                TimeZone = TimeZoneInfo.Utc,
                QueueName = "critical"
            });
    }

    private static TimeSpan CalculateRetryDelay(
        int attemptNumber)
    {
        /*
         * Bounded exponential retry:
         *
         * 1  -> 15 seconds
         * 2  -> 30 seconds
         * 3  -> 60 seconds
         * 4  -> 120 seconds
         * 5+ -> maximum 300 seconds
         */
        var exponent = Math.Clamp(
            attemptNumber - 1,
            0,
            10);

        var multiplier = Math.Pow(
            2,
            exponent);

        var calculatedSeconds =
            MinimumRetryDelay.TotalSeconds *
            multiplier;

        var boundedSeconds = Math.Min(
            calculatedSeconds,
            MaximumRetryDelay.TotalSeconds);

        return TimeSpan.FromSeconds(
            boundedSeconds);
    }
}