using Hangfire;
using Hangfire.Common;
using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Options;

namespace SmartHouse.Modules.Execution.Outbox.Jobs;

public sealed class ExecutionOutboxRecurringJobRegistrationService
    : IHostedService
{
    private readonly IRecurringJobManager _recurringJobs;
    private readonly IConfiguredDatabaseCatalog _databaseCatalog;
    private readonly ExecutionOutboxOptions _options;
    private readonly ILogger<
        ExecutionOutboxRecurringJobRegistrationService> _logger;

    public ExecutionOutboxRecurringJobRegistrationService(
        IRecurringJobManager recurringJobs,
        IConfiguredDatabaseCatalog databaseCatalog,
        IOptions<ExecutionOutboxOptions> options,
        ILogger<
            ExecutionOutboxRecurringJobRegistrationService> logger)
    {
        _recurringJobs = recurringJobs;
        _databaseCatalog = databaseCatalog;
        _options = options.Value;
        _logger = logger;
    }

    public Task StartAsync(
        CancellationToken cancellationToken)
    {
        if (!_options.Enabled)
        {
            _logger.LogInformation(
                "Execution outbox scheduling is disabled. Keep it disabled until Stage 8 handlers are registered.");

            return Task.CompletedTask;
        }

        foreach (var databaseCode in
                 _databaseCatalog.GetConfiguredDatabaseCodes())
        {
            var safeId = BuildSafeJobId(databaseCode);

            var dispatchJob =
                Job.FromExpression<IExecutionOutboxJob>(
                    job => job.DispatchDatabaseAsync(
                        databaseCode,
                        CancellationToken.None));

            _recurringJobs.AddOrUpdate(
                $"execution-outbox-dispatch:{safeId}",
                dispatchJob,
                _options.DispatchCron,
                new RecurringJobOptions
                {
                    TimeZone = TimeZoneInfo.Utc
                });

            var recoveryJob =
                Job.FromExpression<IExecutionOutboxJob>(
                    job => job.RecoverExpiredLeasesAsync(
                        databaseCode,
                        CancellationToken.None));

            _recurringJobs.AddOrUpdate(
                $"execution-outbox-recovery:{safeId}",
                recoveryJob,
                _options.RecoveryCron,
                new RecurringJobOptions
                {
                    TimeZone = TimeZoneInfo.Utc
                });
        }

        return Task.CompletedTask;
    }

    public Task StopAsync(
        CancellationToken cancellationToken) =>
        Task.CompletedTask;

    private static string BuildSafeJobId(
        string databaseCode)
    {
        var characters = databaseCode
            .Trim()
            .Select(character =>
                char.IsLetterOrDigit(character) ||
                character is '-' or '_'
                    ? char.ToLowerInvariant(character)
                    : '-')
            .ToArray();

        return new string(characters);
    }
}
