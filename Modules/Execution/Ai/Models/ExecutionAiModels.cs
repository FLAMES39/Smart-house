using SmartHouse.Modules.Execution.Ai.Constants;

namespace SmartHouse.Modules.Execution.Ai.Models;

public sealed record ExecutionRemediationAssessment
{
    public Guid AssessmentId { get; init; }
    public Guid EventId { get; init; }

    public string AssessmentStatus { get; init; } =
        ExecutionAiAssessmentStatuses.FailedSafe;

    public string AssessmentSource { get; init; } =
        ExecutionAiProviderCodes.DeterministicFallback;

    public string Disposition { get; init; } =
        ExecutionAiDispositionCodes.InsufficientEvidence;

    public string PrimaryDiagnosis { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;

    public decimal ConfidenceScore { get; init; }

    public string ConfidenceLevel { get; init; } =
        ExecutionAiConfidenceLevels.InsufficientEvidence;

    public string ConfidenceRationale { get; init; } =
        string.Empty;

    public IReadOnlyList<ExecutionRemediationEvidenceItem>
        Evidence
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiLikelyCause>
        LikelyCauses
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiInvestigationStep>
        InvestigationSteps
    { get; init; } = [];

    public IReadOnlyList<ExecutionRemediationRecommendation>
        Recommendations
    { get; init; } = [];

    public IReadOnlyList<ExecutionRemediationActionPolicy>
        ActionPolicies
    { get; init; } = [];

    public IReadOnlyList<string> Uncertainties { get; init; } =
        [];

    public IReadOnlyList<string>
        EscalationConditions
    { get; init; } = [];

    public string EvidenceFingerprint { get; init; } =
        string.Empty;

    public bool WasValidationAdjusted { get; init; }

    public string ProviderCode { get; init; } =
        ExecutionAiProviderCodes.DeterministicFallback;

    public string ModelCode { get; init; } = string.Empty;
    public string PromptVersion { get; init; } = string.Empty;
    public string PolicyVersion { get; init; } = string.Empty;

    public DateTime GeneratedAtUtc { get; init; }
    public DateTime ValidUntilUtc { get; init; }
}

public sealed record ExecutionRemediationEvidenceItem
{
    public string Key { get; init; } = string.Empty;
    public string Label { get; init; } = string.Empty;
    public string Value { get; init; } = string.Empty;

    public string Reliability { get; init; } = "Verified";

    public string Source { get; init; } = "SmartHouse";
}

public sealed record ExecutionAiLikelyCause
{
    public string Title { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;

    public IReadOnlyList<string> EvidenceKeys { get; init; } =
        [];
}

public sealed record ExecutionAiInvestigationStep
{
    public int Sequence { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Instruction { get; init; } = string.Empty;
    public string ExpectedEvidence { get; init; } = string.Empty;
    public string StopCondition { get; init; } = string.Empty;
}

public sealed record ExecutionRemediationRecommendation
{
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;

    public string Category { get; init; } =
        ExecutionAiRecommendationCategories.Investigation;

    public int Priority { get; init; }

    public string RiskLevel { get; init; } =
        ExecutionAiRiskLevels.Informational;

    public string ActionCode { get; init; } =
        ExecutionRemediationActionCodes.Investigate;

    public string IconCss { get; init; } = "e-info";

    public bool PolicyAllowsAction { get; init; }

    public bool AiRecommendsAction { get; init; }

    public string Reason { get; init; } = string.Empty;
    public string ExpectedOutcome { get; init; } = string.Empty;

    public IReadOnlyList<string> Preconditions { get; init; } =
        [];

    public IReadOnlyList<string> EvidenceKeys { get; init; } =
        [];
}

public sealed record ExecutionRemediationActionPolicy
{
    public string ActionCode { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;

    public bool IsSystemOperation { get; init; }
    public bool IsAllowed { get; init; }
    public bool IsRecommendedByPolicy { get; init; }
    public bool RequiresOperatorConfirmation { get; init; }

    public string RiskLevel { get; init; } =
        ExecutionAiRiskLevels.Moderate;

    public string Reason { get; init; } = string.Empty;

    public IReadOnlyList<string> Preconditions { get; init; } =
        [];
}

public sealed record ExecutionRemediationPolicyResult
{
    public string PolicyVersion { get; init; } = string.Empty;

    public string Disposition { get; init; } =
        ExecutionAiDispositionCodes.InsufficientEvidence;

    public IReadOnlyList<ExecutionRemediationActionPolicy>
        Actions
    { get; init; } = [];

    public IReadOnlyList<string> Warnings { get; init; } = [];

    public ExecutionRemediationActionPolicy? Find(
        string? actionCode)
    {
        if (string.IsNullOrWhiteSpace(actionCode))
            return null;

        return Actions.FirstOrDefault(action =>
            string.Equals(
                action.ActionCode,
                actionCode.Trim(),
                StringComparison.OrdinalIgnoreCase));
    }
}

public sealed record ExecutionAiEvidencePackage
{
    public Guid EventId { get; init; }
    public Guid CorrelationId { get; init; }
    public Guid? CommandId { get; init; }

    public string DatabaseCode { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public string EventStatus { get; init; } = string.Empty;

    public string AggregateType { get; init; } = string.Empty;
    public string AggregateId { get; init; } = string.Empty;

    public int SchemaVersion { get; init; }
    public int AttemptCount { get; init; }
    public int MaximumAttempts { get; init; }

    public DateTime OccurredAtUtc { get; init; }
    public DateTime AvailableAtUtc { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }

    public decimal EventAgeMinutes { get; init; }

    public string? LockedBy { get; init; }
    public DateTime? LockedUntilUtc { get; init; }
    public bool HasActiveEventLease { get; init; }
    public bool HasExpiredEventLease { get; init; }

    public string? LastErrorCode { get; init; }
    public string? LastError { get; init; }

    public string SanitizedPayloadJson { get; init; } =
        string.Empty;

    public bool IsKnownEventType { get; init; }

    public ExecutionHandlerRegistrySnapshot HandlerRegistry
    {
        get;
        init;
    } = new();

    public IReadOnlyList<ExecutionAiHandlerEvidence>
        HandlerDeliveries
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiOperationEvidence>
        Operations
    { get; init; } = [];

    public ExecutionAiHealthEvidence? Health { get; init; }

    public IReadOnlyList<string>
        CollectionWarnings
    { get; init; } = [];

    public string RequestedByUserId { get; init; } =
        string.Empty;

    public DateTime CollectedAtUtc { get; init; }
}

public sealed record ExecutionHandlerRegistrySnapshot
{
    public bool InspectionSucceeded { get; init; }

    public bool HasRegisteredHandler { get; init; }

    public IReadOnlyList<string> RegisteredHandlerNames
    {
        get;
        init;
    } = [];

    public IReadOnlyList<string> InspectionWarnings
    {
        get;
        init;
    } = [];
}

public sealed record ExecutionAiHandlerEvidence
{
    public string HandlerName { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public int AttemptCount { get; init; }

    public DateTime? StartedAtUtc { get; init; }
    public DateTime? LastAttemptAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }

    public string? LockedBy { get; init; }
    public DateTime? LockedUntilUtc { get; init; }

    public string? ErrorCode { get; init; }
    public string? Error { get; init; }
}

public sealed record ExecutionAiOperationEvidence
{
    public Guid OperationId { get; init; }
    public string OperationType { get; init; } = string.Empty;
    public string Status { get; init; } = string.Empty;
    public string ActorUserId { get; init; } = string.Empty;
    public string? ReasonCode { get; init; }
    public string? Comment { get; init; }
    public string? PreviousStatus { get; init; }
    public string? ResultingStatus { get; init; }
    public string? ErrorCode { get; init; }
    public DateTime CreatedAtUtc { get; init; }
    public DateTime? CompletedAtUtc { get; init; }
}

public sealed record ExecutionAiHealthEvidence
{
    public string OverallStatus { get; init; } = string.Empty;

    public long PendingCommands { get; init; }
    public long StaleCommands { get; init; }
    public long PendingOutbox { get; init; }
    public long RetryOutbox { get; init; }
    public long DeadLetterOutbox { get; init; }
    public long ExpiredEventLeases { get; init; }
    public long ExpiredHandlerLeases { get; init; }
    public long WorkflowIntegrityFindings { get; init; }
    public long FailedNotificationDeliveries { get; init; }

    public DateTime CapturedAtUtc { get; init; }
}

public sealed record ExecutionOperationalRunbook
{
    public string Code { get; init; } = string.Empty;
    public string Diagnosis { get; init; } = string.Empty;

    public IReadOnlyList<ExecutionAiLikelyCause>
        LikelyCauses
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiInvestigationStep>
        InvestigationSteps
    { get; init; } = [];

    public IReadOnlyList<string>
        EscalationConditions
    { get; init; } = [];
}

public sealed record ExecutionAiKnowledgeContext
{
    public IReadOnlyList<ExecutionOperationalRunbook>
        Runbooks
    { get; init; } = [];

    public IReadOnlyList<string> SafetyRules { get; init; } =
        [];
}

public sealed record ExecutionAiProviderRequest
{
    public Guid RequestId { get; init; }
    public ExecutionAiEvidencePackage Evidence { get; init; } =
        new();

    public ExecutionRemediationPolicyResult Policy { get; init; } =
        new();

    public ExecutionAiKnowledgeContext Knowledge { get; init; } =
        new();

    public string PromptVersion { get; init; } = string.Empty;
}

public sealed record ExecutionAiProviderResponse
{
    public bool Succeeded { get; init; }
    public string ProviderCode { get; init; } =
        ExecutionAiProviderCodes.Gemini;

    public string ModelCode { get; init; } = string.Empty;
    public string? FailureCode { get; init; }
    public string? FailureMessage { get; init; }

    public ExecutionAiGeneratedAssessment? Assessment
    {
        get;
        init;
    }

    public static ExecutionAiProviderResponse Failure(
        string providerCode,
        string modelCode,
        string code,
        string message) =>
        new()
        {
            Succeeded = false,
            ProviderCode = providerCode,
            ModelCode = modelCode,
            FailureCode = code,
            FailureMessage = message
        };
}

public sealed record ExecutionAiGeneratedAssessment
{
    public string PrimaryDiagnosis { get; init; } = string.Empty;
    public string Summary { get; init; } = string.Empty;

    public decimal ConfidenceScore { get; init; }

    public string ConfidenceRationale { get; init; } =
        string.Empty;

    public IReadOnlyList<ExecutionAiGeneratedCause>
        LikelyCauses
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiGeneratedStep>
        InvestigationSteps
    { get; init; } = [];

    public IReadOnlyList<ExecutionAiGeneratedRecommendation>
        Recommendations
    { get; init; } = [];

    public IReadOnlyList<string> Uncertainties { get; init; } =
        [];

    public IReadOnlyList<string>
        EscalationConditions
    { get; init; } = [];
}

public sealed record ExecutionAiGeneratedCause
{
    public string Title { get; init; } = string.Empty;
    public string Explanation { get; init; } = string.Empty;
    public IReadOnlyList<string> EvidenceKeys { get; init; } =
        [];
}

public sealed record ExecutionAiGeneratedStep
{
    public int Sequence { get; init; }
    public string Title { get; init; } = string.Empty;
    public string Instruction { get; init; } = string.Empty;
    public string ExpectedEvidence { get; init; } = string.Empty;
    public string StopCondition { get; init; } = string.Empty;
}

public sealed record ExecutionAiGeneratedRecommendation
{
    public string Code { get; init; } = string.Empty;
    public string Title { get; init; } = string.Empty;
    public string Description { get; init; } = string.Empty;
    public string Category { get; init; } = string.Empty;
    public int Priority { get; init; }
    public string RiskLevel { get; init; } = string.Empty;
    public string ActionCode { get; init; } = string.Empty;
    public bool Recommended { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string ExpectedOutcome { get; init; } = string.Empty;

    public IReadOnlyList<string> Preconditions { get; init; } =
        [];

    public IReadOnlyList<string> EvidenceKeys { get; init; } =
        [];
}

public sealed record ExecutionAiFeedbackCommand
{
    public Guid FeedbackId { get; init; } = Guid.NewGuid();
    public Guid AssessmentId { get; init; }
    public Guid EventId { get; init; }

    public string ActorUserId { get; init; } = string.Empty;

    public int Rating { get; init; }
    public string? Comment { get; init; }

    public string? SelectedActionCode { get; init; }
    public bool? OperationSucceeded { get; init; }
    public string? ResolutionCode { get; init; }

    public DateTime CreatedAtUtc { get; init; } =
        DateTime.UtcNow;
}