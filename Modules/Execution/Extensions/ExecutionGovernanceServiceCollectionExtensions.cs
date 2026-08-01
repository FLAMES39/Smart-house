using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Governance.Interfaces;
using SmartHouse.Modules.Execution.Governance.Repositories;
using SmartHouse.Modules.Execution.Governance.Services;
using SmartHouse.Modules.Execution.Governance.Validation;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Repositories;
using SmartHouse.Modules.Execution.Outbox.Services;

namespace SmartHouse.Modules.Execution.Governance.Extensions;

public static class ExecutionGovernanceServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionGovernanceFoundation(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<
            IExecutionCommandJournalRepository,
            ExecutionCommandJournalRepository>();

        services.AddSingleton<
            IExecutionOperationContextAccessor,
            ExecutionOperationContextAccessor>();

        services.AddScoped<
            IExecutionHandlerLeaseRenewer,
            ExecutionHandlerLeaseRenewer>();

        services.AddScoped<ExecutionHandlerLeaseHeartbeat>();
        services.AddHostedService<ExecutionArchitectureRegistrationValidator>();

        return services;
    }
}
