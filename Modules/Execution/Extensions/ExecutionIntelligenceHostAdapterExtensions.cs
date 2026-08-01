using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Intelligence.Adapters;
using SmartHouse.Modules.Execution.Intelligence.Integration;
using SmartHouse.Modules.Execution.Intelligence.Jobs;
using SmartHouse.Modules.Execution.Intelligence.Services;

namespace SmartHouse.Modules.Execution.Intelligence.Extensions;

public static class ExecutionIntelligenceHostAdapterExtensions
{
    public static IServiceCollection AddExecutionIntelligenceSmartHouseAdapters(this IServiceCollection services)
    {
        services.AddScoped<ICurrentExecutionActor, CurrentExecutionActorAdapter>();
        services.AddScoped<IExecutionIntelligencePermissionGateway, ExecutionIntelligencePermissionGateway>();
        services.AddSingleton<IExecutionIntelligenceTenantCatalog, ExecutionIntelligenceTenantCatalog>();
        services.AddScoped<IExecutionIntelligenceOutboxWriter, ExecutionIntelligenceOutboxWriter>();
        services.AddScoped<IExecutionIntelligenceRealtimeGateway, ExecutionIntelligenceRealtimeGateway>();
        services.AddScoped<IExecutionIntelligenceNotificationGateway, ExecutionIntelligenceNotificationGateway>();
        return services;
    }
}
