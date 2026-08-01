using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Interfaces;

public interface IExecutionModelRegistryRepository
{
    Task<ExecutionRiskModelDefinition?> GetActiveAsync(string databaseCode, string modelCode, CancellationToken cancellationToken = default);
    Task<ExecutionRiskModelDefinition?> GetByIdAsync(string databaseCode, Guid modelVersionId, CancellationToken cancellationToken = default);
    Task<bool> VersionExistsAsync(string databaseCode, string modelCode, string version, CancellationToken cancellationToken = default);
    Task<Guid> CreateVersionAsync(string databaseCode, ExecutionRiskModelDefinition definition, string actorUserId, string justification, CancellationToken cancellationToken = default);
    Task<bool> DecideAsync(string databaseCode, ModelDecisionCommand command, string actorUserId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<ExecutionRiskModelDefinition>> GetVersionsAsync(string databaseCode, string modelCode, CancellationToken cancellationToken = default);
}

public interface IExecutionModelRegistryService
{
    Task<ExecutionRiskModelDefinition> GetRequiredActiveAsync(string databaseCode, CancellationToken cancellationToken = default);
    Task<Guid> CreateDraftAsync(string databaseCode, ExecutionRiskModelDefinition definition, string justification, CancellationToken cancellationToken = default);
    Task ApproveAsync(ModelDecisionCommand command, CancellationToken cancellationToken = default);
    Task RejectAsync(ModelDecisionCommand command, CancellationToken cancellationToken = default);
}

public interface IForecastOutcomeRepository
{
    Task CaptureAsync(ForecastOutcomeCapture outcome, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<(decimal Probability, bool CompletedOnTime, int DelayErrorDays)>> GetEvaluationSamplesAsync(string databaseCode, Guid modelVersionId, DateTime fromUtc, DateTime toUtc, CancellationToken cancellationToken = default);
}

public interface IForecastOutcomeService { Task CaptureAsync(ForecastOutcomeCapture outcome, CancellationToken cancellationToken = default); }
public interface IExecutionModelEvaluationService { Task<IReadOnlyList<ModelEvaluationMetric>> EvaluateAsync(string databaseCode, CancellationToken cancellationToken = default); }

public interface IRecommendationGovernanceRepository
{
    Task<RecommendationDecisionResult> DecideAsync(RecommendationDecisionCommand command, string actorUserId, string actorDisplayName, CancellationToken cancellationToken = default);
    Task ExpireAsync(string databaseCode, DateTime nowUtc, CancellationToken cancellationToken = default);
}

public interface IRecommendationGovernanceService
{
    Task<RecommendationDecisionResult> DecideAsync(RecommendationDecisionCommand command, CancellationToken cancellationToken = default);
}

public interface IExecutionIntelligenceRunLeaseRepository
{
    Task<(bool Acquired, Guid LeaseToken)> TryAcquireAsync(string databaseCode, string scopeKey, TimeSpan duration, CancellationToken cancellationToken = default);
    Task<bool> RenewAsync(string databaseCode, string scopeKey, Guid leaseToken, TimeSpan duration, CancellationToken cancellationToken = default);
    Task ReleaseAsync(string databaseCode, string scopeKey, Guid leaseToken, CancellationToken cancellationToken = default);
    Task<int> RecoverStaleRunsAsync(string databaseCode, DateTime staleBeforeUtc, CancellationToken cancellationToken = default);
}

public interface IExecutionIntelligenceEventPublisher
{
    Task PublishAsync(string databaseCode, string eventType, string aggregateType, string aggregateId, object payload, Guid correlationId, CancellationToken cancellationToken = default);
}

public interface IExecutionIntelligenceAccessEvaluator
{
    Task DemandViewAsync(string databaseCode, string? projectCode, CancellationToken cancellationToken = default);
    Task DemandOperateAsync(string databaseCode, string? projectCode, CancellationToken cancellationToken = default);
    Task DemandAdminAsync(string databaseCode, CancellationToken cancellationToken = default);
}

public interface IExecutionIntelligenceHealthContributor { Task<IntelligenceHealthContribution> GetAsync(string databaseCode, CancellationToken cancellationToken = default); }
public interface IExecutionIntelligenceRetentionService { Task<int> ExecuteAsync(string databaseCode, CancellationToken cancellationToken = default); }
public interface IExecutionIntelligenceBackfillService { Task<IntelligenceRunSummary> RunAsync(string databaseCode, DateTime fromUtc, DateTime toUtc, string? projectCode = null, CancellationToken cancellationToken = default); }
