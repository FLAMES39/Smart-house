using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Policies;
using SmartHouse.Modules.Execution.Repositories;

namespace SmartHouse.Modules.Execution.Services;

public static class ExecutionLifecycleServiceCollectionExtensions
{
    public static IServiceCollection AddTaskExecutionLifecycle(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<ITaskResumePolicy, TaskResumePolicy>();
        services.AddScoped<ITaskLifecycleRepository, TaskLifecycleRepository>();
        services.AddScoped<ITaskLifecycleCommandService, TaskLifecycleCommandService>();

        services.AddScoped<ITaskReopenWorkflowRepository, TaskReopenWorkflowRepository>();
        services.AddScoped<ITaskReopenWorkflowService, TaskReopenWorkflowService>();
        services.AddScoped<ITaskReopenQueryService, TaskReopenQueryService>();

        return services;
    }
}
