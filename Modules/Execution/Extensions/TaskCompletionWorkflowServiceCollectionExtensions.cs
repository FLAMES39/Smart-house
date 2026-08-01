using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.DependencyInjection.Extensions;
using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Repositories;
using SmartHouse.Modules.Execution.Services;

namespace SmartHouse.Modules.Execution.Extensions;

public static class TaskCompletionWorkflowServiceCollectionExtensions
{
    public static IServiceCollection AddTaskCompletionApprovalWorkflow(this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.TryAddScoped<ITaskCompletionWorkflowRepository,TaskCompletionWorkflowRepository>();
        services.TryAddScoped<ITaskCompletionWorkflowCoordinator,TaskCompletionWorkflowCoordinator>();
        services.Replace(ServiceDescriptor.Scoped<ITaskCompletionVerificationCommandService,TaskCompletionApprovalCommandService>());
        services.Replace(ServiceDescriptor.Scoped<ITaskCompletionVerificationQueryRepository, TaskCompletionVerificationQueryRepository>());
        services.TryAddScoped<ITaskCompletionVerificationQueryService,TaskCompletionVerificationQueryService>();
        return services;
    }
}
