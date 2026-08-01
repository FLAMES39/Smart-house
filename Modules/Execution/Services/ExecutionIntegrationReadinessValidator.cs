using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Options;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionIntegrationReadinessValidator : IHostedService
{
    private readonly IServiceScopeFactory _scopeFactory;
    private readonly IConfiguredDatabaseCatalog _databases;
    private readonly ExecutionIntegrationOptions
        _integrationOptions;
    private readonly ExecutionOutboxOptions _outboxOptions;
    private readonly ILogger<
        ExecutionIntegrationReadinessValidator> _logger;

    public ExecutionIntegrationReadinessValidator(
        IServiceScopeFactory scopeFactory,
        IConfiguredDatabaseCatalog databases,
        IOptions<ExecutionIntegrationOptions>
            integrationOptions,
        IOptions<ExecutionOutboxOptions> outboxOptions,
        ILogger<ExecutionIntegrationReadinessValidator>
            logger)
    {
        _scopeFactory = scopeFactory;
        _databases = databases;
        _integrationOptions =
            integrationOptions.Value;
        _outboxOptions = outboxOptions.Value;
        _logger = logger;
    }

    public async Task StartAsync(
        CancellationToken cancellationToken)
    {
        if (!_integrationOptions
                .ValidateConfigurationOnStartup ||
            !_outboxOptions.Enabled ||
            !_integrationOptions.EnableNotifications)
        {
            return;
        }

        var allIssues =
            new List<
                ExecutionIntegrationValidationIssue>();

        foreach (var databaseCode in
                 _databases.GetConfiguredDatabaseCodes())
        {
            await using var scope =
                _scopeFactory.CreateAsyncScope();

            var repository =
                scope.ServiceProvider.GetRequiredService<
                    IExecutionIntegrationRepository>();

            var issues =
                await repository
                    .ValidateConfigurationAsync(
                        databaseCode,
                        cancellationToken);

            allIssues.AddRange(issues);
        }

        if (allIssues.Count == 0)
        {
            _logger.LogInformation(
                "Stage 8 execution integration " +
                "configuration validation passed.");

            return;
        }

        var message = string.Join(
            Environment.NewLine,
            allIssues.Select(issue =>
                $"[{issue.DatabaseCode}] " +
                $"{issue.Code}: {issue.Message}"));

        throw new InvalidOperationException(
            "Execution outbox cannot be enabled " +
            "because Stage 8 configuration is " +
            "incomplete:" +
            Environment.NewLine +
            message);
    }

    public Task StopAsync(
        CancellationToken cancellationToken)
    {
        return Task.CompletedTask;
    }
}
