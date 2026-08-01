using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Interfaces;

public interface IExecutionIntelligenceRepository
{
    Task<IReadOnlyList<string>> GetProjectCodesAsync(string databaseCode, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<TaskIntelligenceSourceRow>> LoadTaskSourcesAsync(string databaseCode, string projectCode, CancellationToken cancellationToken = default);
    Task<Guid> BeginRunAsync(string databaseCode, string modelVersion, CancellationToken cancellationToken = default);
    Task SaveTaskForecastAsync(TaskIntelligenceFeatures features, TaskForecast forecast, IReadOnlyList<IntelligenceRecommendation> recommendations, CancellationToken cancellationToken = default);
    Task SaveProjectForecastAsync(ProjectForecast forecast, CancellationToken cancellationToken = default);
    Task CompleteRunAsync(IntelligenceRunSummary summary, CancellationToken cancellationToken = default);
    Task FailRunAsync(string databaseCode, Guid runId, string error, CancellationToken cancellationToken = default);
    Task<IntelligenceDashboard> GetDashboardAsync(string databaseCode, string? projectCode, int take, CancellationToken cancellationToken = default);
}

public interface ITaskFeatureEngineeringService
{
    TaskIntelligenceFeatures Build(TaskIntelligenceSourceRow source, DateTime calculatedAtUtc);
}

public interface ITaskRiskScoringEngine
{
    TaskForecast Score(string databaseCode, Guid runId, TaskIntelligenceFeatures features, string modelVersion);
}

public interface IIntelligenceRecommendationEngine
{
    IReadOnlyList<IntelligenceRecommendation> Build(TaskForecast forecast, TaskIntelligenceFeatures features, int maximumRecommendations);
}

public interface IExecutionPredictiveIntelligenceService
{
    Task<IntelligenceRunSummary> RunAsync(string databaseCode, string? projectCode = null, CancellationToken cancellationToken = default);
    Task<IntelligenceDashboard> GetDashboardAsync(string databaseCode, string? projectCode = null, int take = 25, CancellationToken cancellationToken = default);
}

public interface IExecutionIntelligenceRecurringJob
{
    Task RunAsync(CancellationToken cancellationToken = default);
}
