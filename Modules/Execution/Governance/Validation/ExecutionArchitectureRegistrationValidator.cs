using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Readiness;

namespace SmartHouse.Modules.Execution.Governance.Validation;

public sealed class ExecutionArchitectureRegistrationValidator : IHostedService
{
    private readonly IServiceProvider _services;
    private readonly ILogger<ExecutionArchitectureRegistrationValidator> _logger;

    public ExecutionArchitectureRegistrationValidator(
        IServiceProvider services,
        ILogger<ExecutionArchitectureRegistrationValidator> logger)
    {
        _services = services;
        _logger = logger;
    }

    public Task StartAsync(CancellationToken cancellationToken)
    {
        using var scope = _services.CreateScope();
        ValidateSingle<ITaskCompletionVerificationCommandService>(scope.ServiceProvider);
        ValidateSingle<ITaskCompletionVerificationQueryRepository>(scope.ServiceProvider);
        ValidateRequired<IStartTaskReadinessEvaluator>(scope.ServiceProvider);

        _logger.LogInformation(
            "Execution architecture registration validation completed successfully.");

        return Task.CompletedTask;
    }

    public Task StopAsync(CancellationToken cancellationToken) =>
        Task.CompletedTask;

    private static void ValidateSingle<TService>(IServiceProvider services)
        where TService : notnull
    {
        var registrations = services.GetServices<TService>().ToArray();
        if (registrations.Length != 1)
        {
            throw new InvalidOperationException(
                $"Exactly one {typeof(TService).FullName} registration is required; found {registrations.Length}.");
        }
    }

    private static void ValidateRequired<TService>(IServiceProvider services)
        where TService : notnull
    {
        _ = services.GetRequiredService<TService>();
    }
}
