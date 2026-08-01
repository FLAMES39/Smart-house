using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Policies;
using SmartHouse.Modules.Execution.Repositories;

namespace SmartHouse.Modules.Execution.Services;

public static class ExecutionProgressServiceCollectionExtensions
{
    public static IServiceCollection AddTaskProgressExecution(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ITaskProgressPolicy, TaskProgressPolicy>();
        services.AddScoped<ITaskProgressRepository, TaskProgressRepository>();
        services.AddScoped<ITaskRollupService, TaskRollupService>();
        services.AddScoped<
            ITaskProgressCommandService,
            TaskProgressCommandService>();

        return services;
    }
}
