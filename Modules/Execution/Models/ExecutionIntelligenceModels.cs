using System.Text.Json.Serialization;

namespace SmartHouse.Modules.Execution.Intelligence.Models;

public sealed record TaskIntelligenceSourceRow
{
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskName { get; init; } = string.Empty;
    public string? ParentTaskId { get; init; }
    public string? Priority { get; init; }
    public string? BaselineStartText { get; init; }
    public string? BaselineEndText { get; init; }
    public string? ActualStartText { get; init; }
    public string? ActualEndText { get; init; }
    public string? BaselineDurationText { get; init; }
    public string? DurationText { get; init; }
    public string? BaselineWorkHoursText { get; init; }
    public string? WorkHoursText { get; init; }
    public string? ProgressText { get; init; }
    public string? Status { get; init; }
    public string? Predecessor { get; init; }
    public string? ExecutionState { get; init; }
    public string? ExecutionPhase { get; init; }
    public string? VerificationStatus { get; init; }
    public string? StateReasonCode { get; init; }
    public DateTime? StateEffectiveAtUtc { get; init; }
    public DateTime? ExpectedResolutionAtUtc { get; init; }
    public DateTime? LastChangedAtUtc { get; init; }
    public long ExecutionVersion { get; init; }
    public int HistoryEventCount { get; init; }
    public int ProgressEventCount { get; init; }
    public int ReworkEventCount { get; init; }
    public int BlockEventCount { get; init; }
    public int PauseEventCount { get; init; }
    public int VerificationSubmissionCount { get; init; }
    public DateTime? FirstExecutionEventAtUtc { get; init; }
    public DateTime? LastExecutionEventAtUtc { get; init; }
    public decimal? FirstRecordedProgress { get; init; }
    public decimal? LastRecordedProgress { get; init; }
    public int AssignedResourceCount { get; init; }
    public int ActiveAssignedResourceCount { get; init; }
    public decimal TotalAssignedUnits { get; init; }
    public decimal MaximumSingleResourceUnits { get; init; }
    public int OpenDependencyCount { get; init; }
    public int TotalDependencyCount { get; init; }
}

public sealed record TaskIntelligenceFeatures
{
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskName { get; init; } = string.Empty;
    public DateTime CalculatedAtUtc { get; init; }
    public DateTime? BaselineStartUtc { get; init; }
    public DateTime? BaselineEndUtc { get; init; }
    public DateTime? ActualStartUtc { get; init; }
    public DateTime? ActualEndUtc { get; init; }
    public decimal ProgressPercent { get; init; }
    public decimal ExpectedProgressPercent { get; init; }
    public decimal ScheduleVariancePercent { get; init; }
    public decimal ProgressVelocityPerDay { get; init; }
    public decimal RemainingProgressPercent { get; init; }
    public decimal EstimatedRemainingDays { get; init; }
    public int DaysUntilBaselineEnd { get; init; }
    public int DaysSinceLastActivity { get; init; }
    public int HistoryEventCount { get; init; }
    public int ReworkEventCount { get; init; }
    public int BlockEventCount { get; init; }
    public int PauseEventCount { get; init; }
    public int AssignedResourceCount { get; init; }
    public decimal ResourceConcentrationPercent { get; init; }
    public decimal ResourceLoadPercent { get; init; }
    public int OpenDependencyCount { get; init; }
    public int TotalDependencyCount { get; init; }
    public decimal DependencyExposurePercent { get; init; }
    public string ExecutionState { get; init; } = string.Empty;
    public string Priority { get; init; } = string.Empty;
    public bool IsBlocked { get; init; }
    public bool IsPaused { get; init; }
    public bool IsCompleted { get; init; }
    public bool HasReliableHistory { get; init; }
    public decimal DataQualityScore { get; init; }
}

public sealed record RiskFactor
{
    public string SignalCode { get; init; } = string.Empty;
    public string SignalName { get; init; } = string.Empty;
    public decimal RawValue { get; init; }
    public decimal NormalizedValue { get; init; }
    public decimal Weight { get; init; }
    public decimal Contribution { get; init; }
    public string Direction { get; init; } = "Risk";
    public string Explanation { get; init; } = string.Empty;
}

public sealed record TaskForecast
{
    public Guid ForecastId { get; init; }
    public Guid RunId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string TaskName { get; init; } = string.Empty;
    public DateTime CalculatedAtUtc { get; init; }
    public DateTime? BaselineEndUtc { get; init; }
    public DateTime? ForecastEndUtc { get; init; }
    public decimal ForecastCompletionProbability { get; init; }
    public decimal RiskScore { get; init; }
    public string RiskLevel { get; init; } = string.Empty;
    public string ForecastStatus { get; init; } = string.Empty;
    public int ForecastDelayDays { get; init; }
    public decimal ConfidenceScore { get; init; }
    public Guid ModelVersionId { get; init; }
    public string ModelVersion { get; init; } = string.Empty;
    public IReadOnlyList<RiskFactor> Factors { get; init; } = Array.Empty<RiskFactor>();
}

public sealed record ProjectForecast
{
    public Guid ForecastId { get; init; }
    public Guid RunId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public DateTime CalculatedAtUtc { get; init; }
    public int TotalTasks { get; init; }
    public int ActiveTasks { get; init; }
    public int AtRiskTasks { get; init; }
    public int CriticalTasks { get; init; }
    public decimal AverageRiskScore { get; init; }
    public decimal ForecastCompletionProbability { get; init; }
    public DateTime? ForecastProjectEndUtc { get; init; }
    public int ForecastDelayDays { get; init; }
    public string RiskLevel { get; init; } = string.Empty;
    public decimal ConfidenceScore { get; init; }
    public Guid ModelVersionId { get; init; }
    public string ModelVersion { get; init; } = string.Empty;
}

public sealed record IntelligenceRecommendation
{
    public Guid RecommendationId { get; init; }
    public Guid ForecastId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public string TaskId { get; init; } = string.Empty;
    public string RecommendationCode { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Priority { get; init; } = string.Empty;
    public string Status { get; init; } = "Open";
    public string? SuggestedOwnerRoleCode { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? ExpiresAtUtc { get; init; }
}

public sealed record IntelligenceRunSummary
{
    public Guid RunId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public DateTime StartedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
    public int ProjectCount { get; init; }
    public int TaskCount { get; init; }
    public int AtRiskTaskCount { get; init; }
    public int CriticalTaskCount { get; init; }
    public int RecommendationCount { get; init; }
    public string? Error { get; init; }
}

public sealed record IntelligenceDashboard
{
    public DateTime GeneratedAtUtc { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string? ProjectCode { get; init; }
    public ProjectForecast? Project { get; init; }
    public IReadOnlyList<TaskForecast> HighestRiskTasks { get; init; } = Array.Empty<TaskForecast>();
    public IReadOnlyList<IntelligenceRecommendation> OpenRecommendations { get; init; } = Array.Empty<IntelligenceRecommendation>();
    public IReadOnlyList<IntelligenceRunSummary> RecentRuns { get; init; } = Array.Empty<IntelligenceRunSummary>();
}
