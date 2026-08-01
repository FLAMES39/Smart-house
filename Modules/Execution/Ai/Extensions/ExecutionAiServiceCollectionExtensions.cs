using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Options;
using SmartHouse.Modules.Execution.Ai.Providers;
using SmartHouse.Modules.Execution.Ai.Repositories;
using SmartHouse.Modules.Execution.Ai.Services;

namespace SmartHouse.Modules.Execution.Ai.Extensions;

public static class ExecutionAiServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionAiCopilot(
        this IServiceCollection services,
        IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);
        ArgumentNullException.ThrowIfNull(configuration);

        services
            .AddOptions<ExecutionAiOptions>()
            .Bind(
                configuration.GetSection(
                    ExecutionAiOptions.SectionName))
            .Validate(
                options =>
                    options.TimeoutSeconds is >= 5 and <= 120,
                "ExecutionAi:TimeoutSeconds must be between 5 and 120.")
            .Validate(
                options =>
                    options.AssessmentCacheMinutes is >= 1 and <= 1440,
                "ExecutionAi:AssessmentCacheMinutes must be between " +
                "1 and 1440.")
            .Validate(
                options =>
                    options.MaxOutputTokens is >= 500 and <= 8000,
                "ExecutionAi:MaxOutputTokens must be between 500 and 8000.")
            .ValidateOnStart();

        services.AddScoped<
            IExecutionHandlerRegistryInspector,
            ExecutionHandlerRegistryInspector>();

        services.AddScoped<
            IExecutionAiEvidenceCollector,
            ExecutionAiEvidenceCollector>();

        services.AddScoped<
            IExecutionAiEvidenceSanitizer,
            ExecutionAiEvidenceSanitizer>();

        services.AddScoped<
            IExecutionRemediationPolicyService,
            ExecutionRemediationPolicyService>();

        services.AddScoped<
            IExecutionAiKnowledgeService,
            ExecutionAiKnowledgeService>();

        services.AddScoped<
            IExecutionAiConfidenceService,
            ExecutionAiConfidenceService>();

        services.AddScoped<
            IExecutionAiResponseValidator,
            ExecutionAiResponseValidator>();

        services.AddScoped<
            IExecutionAiAssessmentRepository,
            ExecutionAiAssessmentRepository>();

        services.AddHttpClient<
            GeminiExecutionAiProvider>(client =>
            {
                // The provider applies a linked per-request timeout.
                client.Timeout = Timeout.InfiniteTimeSpan;
            });

        services.AddScoped<IExecutionAiProvider>(provider =>
            provider.GetRequiredService<
                GeminiExecutionAiProvider>());

        services.AddScoped<
            IExecutionAiCopilotService,
            ExecutionAiCopilotService>();

        return services;
    }
}