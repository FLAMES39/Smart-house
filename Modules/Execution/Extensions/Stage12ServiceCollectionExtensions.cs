using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Services;
using SmartHouse.Modules.Execution.Realtime;
using SmartHouse.Modules.Execution.Security;

namespace SmartHouse.Modules.Execution.Extensions;

public static class Stage12ServiceCollectionExtensions
{
    public static IServiceCollection AddStage12ExecutionWorkspace(
        this IServiceCollection services)
    {
        ArgumentNullException.ThrowIfNull(services);

        services.AddScoped<
            IExecutionWorkspaceAccessService,
            ExecutionWorkspaceAccessService>();

        services.AddScoped<
            IStage12RealtimeCoordinator,
            Stage12RealtimeCoordinator>();

        services.AddScoped<
            IStage12TaskWorkspaceGateway,
            Stage12TaskWorkspaceGateway>();

        services.AddScoped<
            IStage12IntelligenceGateway,
            Stage12IntelligenceGateway>();

        services.AddScoped<
            IStage12ModelGovernanceGateway,
            Stage12ModelGovernanceGateway>();

        services.AddScoped<
            IStage12OperationsGateway,
            Stage12OperationsGateway>();

        return services;
    }
}
