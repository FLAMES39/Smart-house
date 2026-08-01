using Hangfire;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Integration;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Jobs;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Execution.Intelligence.Repositories;
using SmartHouse.Modules.Execution.Intelligence.Services;

namespace SmartHouse.Modules.Execution.Intelligence.Extensions;

public static class ExecutionIntelligenceServiceCollectionExtensions
{
    public static IServiceCollection AddExecutionPredictiveIntelligence(this IServiceCollection services,IConfiguration configuration)
    {
        ArgumentNullException.ThrowIfNull(services);ArgumentNullException.ThrowIfNull(configuration);
        services.AddOptions<ExecutionIntelligenceOptions>().Bind(configuration.GetSection("Execution:Intelligence"))
            .Validate(o=>o.BatchSize>0&&o.ForecastHorizonDays>0&&o.StaleActivityDays>0&&o.MaximumRecommendationsPerTask>0,"Positive intelligence limits are required.")
            .Validate(o=>!string.IsNullOrWhiteSpace(o.DefaultModelCode)&&!string.IsNullOrWhiteSpace(o.DefaultModelVersion),"Default model identity is required.")
            .Validate(o=>o.MaximumTenantConcurrency is >0 and <=16,"MaximumTenantConcurrency must be between 1 and 16.")
            .Validate(o=>o.DriftWarningThreshold>=0&&o.DriftCriticalThreshold>o.DriftWarningThreshold,"Drift thresholds are invalid.").ValidateOnStart();

        services.AddScoped<IExecutionIntelligenceRepository,ExecutionIntelligenceRepository>();
        services.AddScoped<ExecutionIntelligenceGovernanceRepository>();
        services.AddScoped<IExecutionModelRegistryRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());
        services.AddScoped<IModelGovernanceWorkflowRepository,ModelGovernanceWorkflowRepository>();
        services.AddScoped<IModelGovernanceWorkflowService,ModelGovernanceWorkflowService>();
        services.AddScoped<IForecastOutcomeRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());
        services.AddScoped<IExecutionModelMetricRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());
        services.AddScoped<IRecommendationGovernanceRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());
        services.AddScoped<IExecutionIntelligenceRunLeaseRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());
        services.AddScoped<IExecutionIntelligenceOperationalRepository>(sp=>sp.GetRequiredService<ExecutionIntelligenceGovernanceRepository>());

        services.AddScoped<ITaskFeatureEngineeringService,TaskFeatureEngineeringService>();
        services.AddSingleton<IConfigurableTaskRiskScoringEngine,ConfigurableExplainableRiskScoringEngine>();
        services.AddSingleton<IIntelligenceRecommendationEngine,IntelligenceRecommendationEngine>();
        //services.AddScoped<IExecutionHealthService, ExecutionModelRegistryService>();
        services.AddScoped<IForecastOutcomeService,ForecastOutcomeService>();
        services.AddScoped<IExecutionModelEvaluationService,ExecutionModelEvaluationService>();
        services.AddScoped<IRecommendationGovernanceService,RecommendationGovernanceService>();
        services.AddScoped<IExecutionIntelligenceAccessEvaluator,ExecutionIntelligenceAccessEvaluator>();
        services.AddScoped<IExecutionIntelligenceHealthContributor,ExecutionIntelligenceHealthContributor>();
        services.AddScoped<IExecutionIntelligenceRetentionService,ExecutionIntelligenceRetentionService>();
        services.AddScoped<IExecutionIntelligenceBackfillService,ExecutionIntelligenceBackfillService>();
        services.AddScoped<IExecutionIntelligenceEventPublisher,ExecutionIntelligenceEventPublisher>();
        services.AddScoped<IExecutionPredictiveIntelligenceService,ExecutionPredictiveIntelligenceService>();
        services.AddScoped<IExecutionIntelligenceRecurringJob,ExecutionIntelligenceRecurringJob>();
        services.AddScoped<ExecutionIntelligenceRecoveryJob>();services.AddScoped<ExecutionIntelligenceEvaluationJob>();services.AddScoped<ExecutionIntelligenceRetentionJob>();
        services.AddHostedService<ExecutionIntelligenceJobRegistrationService>();
        return services;
    }
}

internal sealed class ExecutionIntelligenceJobRegistrationService:BackgroundService
{
    private readonly IRecurringJobManager _jobs;private readonly IOptions<ExecutionIntelligenceOptions> _options;private readonly ILogger<ExecutionIntelligenceJobRegistrationService> _logger;
    public ExecutionIntelligenceJobRegistrationService(IRecurringJobManager jobs,IOptions<ExecutionIntelligenceOptions> options,ILogger<ExecutionIntelligenceJobRegistrationService> logger){_jobs=jobs;_options=options;_logger=logger;}
    protected override async Task ExecuteAsync(CancellationToken token)
    {
        await Task.Delay(TimeSpan.FromSeconds(20),token);var attempt=0;
        while(!token.IsCancellationRequested){attempt++;try{var o=_options.Value;if(!o.Enabled){_logger.LogInformation("Execution intelligence is disabled.");return;}
            var opts=new RecurringJobOptions{TimeZone=TimeZoneInfo.Utc,QueueName=o.QueueName};
            _jobs.AddOrUpdate<IExecutionIntelligenceRecurringJob>("execution-predictive-intelligence",x=>x.RunAsync(CancellationToken.None),o.RecurringCron,opts);
            _jobs.AddOrUpdate<ExecutionIntelligenceRecoveryJob>("execution-intelligence-recovery",x=>x.RunAsync(CancellationToken.None),o.RecoveryCron,opts);
            _jobs.AddOrUpdate<ExecutionIntelligenceEvaluationJob>("execution-intelligence-evaluation",x=>x.RunAsync(CancellationToken.None),o.EvaluationCron,opts);
            _jobs.AddOrUpdate<ExecutionIntelligenceRetentionJob>("execution-intelligence-retention",x=>x.RunAsync(CancellationToken.None),o.RetentionCron,opts);
            _logger.LogInformation("Stage 11A-E recurring jobs registered on queue {Queue}.",o.QueueName);return;}
            catch(Exception ex){var delay=TimeSpan.FromSeconds(Math.Min(300,15*Math.Pow(2,Math.Min(5,attempt-1))));_logger.LogError(ex,"Stage 11 job registration failed. Retry in {Delay}.",delay);await Task.Delay(delay,token);}}
    }
}
