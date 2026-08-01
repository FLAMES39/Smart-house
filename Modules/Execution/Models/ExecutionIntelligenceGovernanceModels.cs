using System.Collections.ObjectModel;

namespace SmartHouse.Modules.Execution.Intelligence.Models;

public sealed record ExecutionIntelligenceOptions
{
    public bool Enabled { get; init; } = true;
    public int BatchSize { get; init; } = 250;
    public int ForecastHorizonDays { get; init; } = 90;
    public int StaleActivityDays { get; init; } = 7;
    public int MinimumHistoryEvents { get; init; } = 2;
    public int MaximumRecommendationsPerTask { get; init; } = 5;
    public string DefaultModelCode { get; init; } = "TASK_EXECUTION_RISK";
    public string DefaultModelVersion { get; init; } = "1.0.0";
    public string RecurringCron { get; init; } = "*/15 * * * *";
    public string EvaluationCron { get; init; } = "0 */6 * * *";
    public string RecoveryCron { get; init; } = "*/10 * * * *";
    public string RetentionCron { get; init; } = "0 2 * * *";
    public string QueueName { get; init; } = "critical";
    public int TenantTimeoutMinutes { get; init; } = 20;
    public int StaleRunMinutes { get; init; } = 45;
    public int FeatureRetentionDays { get; init; } = 365;
    public int ForecastRetentionDays { get; init; } = 730;
    public int RunRetentionDays { get; init; } = 730;
    public int AuditRetentionDays { get; init; } = 2555;
    public decimal DriftWarningThreshold { get; init; } = 0.10m;
    public decimal DriftCriticalThreshold { get; init; } = 0.20m;
    public int MaximumTenantConcurrency { get; init; } = 2;
}

public sealed record ExecutionRiskModelDefinition
{
    public Guid ModelVersionId { get; init; }
    public string ModelCode { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string FeatureSchemaVersion { get; init; } = "1";
    public string Algorithm { get; init; } = "WeightedExplainableScore";
    public IReadOnlyDictionary<string, decimal> Weights { get; init; } = new ReadOnlyDictionary<string, decimal>(new Dictionary<string, decimal>());
    public decimal ModerateThreshold { get; init; } = 25m;
    public decimal HighThreshold { get; init; } = 50m;
    public decimal CriticalThreshold { get; init; } = 75m;
    public DateTime EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtc { get; init; }
    public string Checksum { get; init; } = string.Empty;
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? ApprovedAtUtc { get; init; }
    public long RowVersion { get; init; }
}

public sealed record ModelVersionCommand(Guid CommandId, string DatabaseCode, string ModelCode, string Version, string Justification, long ExpectedRowVersion);
public sealed record ModelDecisionCommand(Guid CommandId, string DatabaseCode, Guid ModelVersionId, string Decision, string Comment, long ExpectedRowVersion);

public sealed record RecommendationDecisionCommand
{
    public Guid CommandId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public Guid RecommendationId { get; init; }
    public string Decision { get; init; } = string.Empty;
    public string ReasonCode { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public long ExpectedRowVersion { get; init; }
}

public sealed record RecommendationDecisionResult(bool Succeeded, string ResultCode, string Message, long? NewRowVersion = null);

public sealed record ForecastOutcomeCapture
{
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string OutcomeType { get; init; } = string.Empty;
    public DateTime OutcomeAtUtc { get; init; }
    public DateTime? ActualCompletionUtc { get; init; }
    public decimal? ActualProgress { get; init; }
    public string? ActualState { get; init; }
    public Guid? CorrelationId { get; init; }
}

public sealed record ModelEvaluationMetric
{
    public Guid MetricId { get; init; }
    public Guid ModelVersionId { get; init; }
    public string MetricCode { get; init; } = string.Empty;
    public decimal MetricValue { get; init; }
    public int SampleSize { get; init; }
    public DateTime WindowStartUtc { get; init; }
    public DateTime WindowEndUtc { get; init; }
    public string Status { get; init; } = "Healthy";
}

public sealed record IntelligenceHealthContribution
{
    public string DatabaseCode { get; init; } = string.Empty;
    public DateTime? LastSuccessfulRunUtc { get; init; }
    public int FailedRuns24Hours { get; init; }
    public int StaleRunningRuns { get; init; }
    public int CriticalForecasts { get; init; }
    public int OpenRecommendations { get; init; }
    public string DriftStatus { get; init; } = "Unknown";
    public string OverallStatus { get; init; } = "Healthy";
}
