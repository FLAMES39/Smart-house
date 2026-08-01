using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Repositories;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Services;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Extensions;

public static class ExecutionOutboxOperationsServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionOutboxOperations(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<
            IExecutionOutboxOperationsRepository,
            ExecutionOutboxOperationsRepository>();

        services.AddScoped<
            IExecutionOutboxOperationsAccessEvaluator,
            ExecutionOutboxOperationsAccessEvaluator>();

        services.AddScoped<
            IExecutionOutboxOperationsService,
            ExecutionOutboxOperationsService>();

        services.AddScoped<
            IExecutionOutboxOperationsQueryService,
            ExecutionOutboxOperationsQueryService>();

        return services;
    }
}
