namespace SmartHouse.Modules.Execution.Ai.Constants;

public static class ExecutionAiProviderCodes
{
    public const string Gemini = "Gemini";
    public const string DeterministicFallback = "DeterministicFallback";
}

public static class ExecutionAiAssessmentStatuses
{
    public const string Completed = "Completed";
    public const string ValidationAdjusted = "ValidationAdjusted";
    public const string ProviderUnavailable = "ProviderUnavailable";
    public const string InsufficientEvidence = "InsufficientEvidence";
    public const string FailedSafe = "FailedSafe";
}

public static class ExecutionAiConfidenceLevels
{
    public const string High = "High";
    public const string Moderate = "Moderate";
    public const string Low = "Low";
    public const string InsufficientEvidence = "InsufficientEvidence";
}

public static class ExecutionAiDispositionCodes
{
    public const string NoActionRequired = "NoActionRequired";
    public const string AwaitAutomaticProcessing =
        "AwaitAutomaticProcessing";

    public const string ConfigurationRequired =
        "ConfigurationRequired";

    public const string OperatorActionAvailable =
        "OperatorActionAvailable";

    public const string OperatorReviewRequired =
        "OperatorReviewRequired";

    public const string ReadOnly = "ReadOnly";
    public const string UnsafeToProceed = "UnsafeToProceed";
    public const string InsufficientEvidence =
        "InsufficientEvidence";
}

public static class ExecutionRemediationActionCodes
{
    // Actual governed system operations.
    public const string Requeue = "Requeue";
    public const string ReplayHandler = "ReplayHandler";
    public const string ReleaseLease = "ReleaseLease";
    public const string Ignore = "Ignore";

    // Advisory actions that never modify system state.
    public const string Wait = "Wait";
    public const string Investigate = "Investigate";
    public const string RepairConfiguration =
        "RepairConfiguration";

    public const string Escalate = "Escalate";
    public const string ReviewAudit = "ReviewAudit";
    public const string NoAction = "NoAction";

    public static IReadOnlySet<string> Known { get; } =
        new HashSet<string>(
        [
            Requeue,
            ReplayHandler,
            ReleaseLease,
            Ignore,
            Wait,
            Investigate,
            RepairConfiguration,
            Escalate,
            ReviewAudit,
            NoAction
        ],
        StringComparer.OrdinalIgnoreCase);

    public static IReadOnlySet<string> SystemOperations { get; } =
        new HashSet<string>(
        [
            Requeue,
            ReplayHandler,
            ReleaseLease,
            Ignore
        ],
        StringComparer.OrdinalIgnoreCase);

    public static bool IsKnown(string? actionCode) =>
        !string.IsNullOrWhiteSpace(actionCode) &&
        Known.Contains(actionCode.Trim());

    public static bool IsSystemOperation(string? actionCode) =>
        !string.IsNullOrWhiteSpace(actionCode) &&
        SystemOperations.Contains(actionCode.Trim());
}

public static class ExecutionAiRecommendationCategories
{
    public const string Diagnosis = "Diagnosis";
    public const string Investigation = "Investigation";
    public const string Configuration = "Configuration";
    public const string Recovery = "Recovery";
    public const string Governance = "Governance";
    public const string Monitoring = "Monitoring";
    public const string Escalation = "Escalation";
    public const string Audit = "Audit";
}

public static class ExecutionAiRiskLevels
{
    public const string Informational = "Informational";
    public const string Low = "Low";
    public const string Moderate = "Moderate";
    public const string High = "High";
    public const string Critical = "Critical";
}

public static class ExecutionAiEvidenceKeys
{
    public const string EventType = "event.type";
    public const string EventStatus = "event.status";
    public const string EventAge = "event.age";
    public const string AttemptCount = "event.attemptCount";
    public const string ErrorCode = "event.errorCode";
    public const string ErrorDetails = "event.errorDetails";
    public const string EventLease = "event.lease";
    public const string HandlerRegistry = "handler.registry";
    public const string HandlerDeliveries = "handler.deliveries";
    public const string OperationAudit = "operation.audit";
    public const string SystemHealth = "system.health";
    public const string EventCatalogue = "event.catalogue";
}