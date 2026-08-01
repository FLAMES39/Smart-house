namespace SmartHouse.Modules.Execution.Constants;

public static class ExecutionIntelligenceEventTypes
{
    public const string ExecutionIntelligenceRunCompleted = "ExecutionIntelligenceRunCompleted";
    public const string ExecutionIntelligenceRunFailed = "ExecutionIntelligenceRunFailed";
    public const string TaskRiskChanged = "TaskRiskChanged";
    public const string TaskForecastChanged = "TaskForecastChanged";
    public const string ProjectForecastChanged = "ProjectForecastChanged";
    public const string CriticalTaskRiskDetected = "CriticalTaskRiskDetected";
    public const string IntelligenceRecommendationGenerated = "IntelligenceRecommendationGenerated";
    public const string IntelligenceRecommendationAccepted = "IntelligenceRecommendationAccepted";
    public const string IntelligenceRecommendationDismissed = "IntelligenceRecommendationDismissed";
    public const string IntelligenceRecommendationCompleted = "IntelligenceRecommendationCompleted";
    public const string IntelligenceModelApproved = "IntelligenceModelApproved";
    public const string IntelligenceModelRejected = "IntelligenceModelRejected";
    public const string IntelligenceModelRetired = "IntelligenceModelRetired";
    public const string IntelligenceModelDriftWarning = "IntelligenceModelDriftWarning";
    public const string IntelligenceModelDriftCritical = "IntelligenceModelDriftCritical";
    public const string ForecastOutcomeCaptured = "ForecastOutcomeCaptured";
    public const string ForecastEvaluationCompleted = "ForecastEvaluationCompleted";

    public static IReadOnlySet<string> All { get; } = new HashSet<string>(
    [
        ExecutionIntelligenceRunCompleted, ExecutionIntelligenceRunFailed, TaskRiskChanged,
        TaskForecastChanged, ProjectForecastChanged, CriticalTaskRiskDetected,
        IntelligenceRecommendationGenerated, IntelligenceRecommendationAccepted,
        IntelligenceRecommendationDismissed, IntelligenceRecommendationCompleted,
        IntelligenceModelApproved, IntelligenceModelRejected, IntelligenceModelRetired,
        IntelligenceModelDriftWarning, IntelligenceModelDriftCritical,
        ForecastOutcomeCaptured, ForecastEvaluationCompleted
    ], StringComparer.OrdinalIgnoreCase);
}
