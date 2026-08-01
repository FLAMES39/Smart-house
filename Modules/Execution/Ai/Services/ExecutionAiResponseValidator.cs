using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Ai.Options;
using SmartHouse.Modules.Execution.Outbox.Constants;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiResponseValidator
    : IExecutionAiResponseValidator
{
    private readonly IExecutionAiConfidenceService _confidence;
    private readonly ExecutionAiOptions _options;

    public ExecutionAiResponseValidator(
        IExecutionAiConfidenceService confidence,
        IOptions<ExecutionAiOptions> options)
    {
        _confidence = confidence ??
            throw new ArgumentNullException(nameof(confidence));

        _options = options?.Value ??
            throw new ArgumentNullException(nameof(options));
    }

    public ExecutionRemediationAssessment ValidateAndBuild(
        Guid assessmentId,
        string evidenceFingerprint,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        ExecutionAiKnowledgeContext knowledge,
        ExecutionAiProviderResponse providerResponse,
        DateTime generatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(policy);
        ArgumentNullException.ThrowIfNull(knowledge);
        ArgumentNullException.ThrowIfNull(providerResponse);

        var evidenceItems = BuildEvidenceItems(evidence);
        var evidenceKeys = evidenceItems
            .Select(item => item.Key)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var evidenceConfidence =
            _confidence.CalculateEvidenceConfidence(evidence);

        if (!providerResponse.Succeeded ||
            providerResponse.Assessment is null)
        {
            return BuildFallback(
                assessmentId,
                evidenceFingerprint,
                evidence,
                policy,
                knowledge,
                evidenceItems,
                evidenceConfidence,
                providerResponse,
                generatedAtUtc);
        }

        var generated = providerResponse.Assessment;
        var adjusted = false;

        var causes = generated.LikelyCauses
            .Take(8)
            .Select(cause => new ExecutionAiLikelyCause
            {
                Title = Limit(
                    cause.Title,
                    200,
                    "Unspecified possible cause"),
                Explanation = Limit(
                    cause.Explanation,
                    700,
                    "No explanation was supplied."),
                EvidenceKeys = FilterEvidenceKeys(
                    cause.EvidenceKeys,
                    evidenceKeys)
            })
            .ToArray();

        var steps = generated.InvestigationSteps
            .Take(10)
            .Select((step, index) =>
                new ExecutionAiInvestigationStep
                {
                    Sequence = index + 1,
                    Title = Limit(
                        step.Title,
                        200,
                        $"Investigation step {index + 1}"),
                    Instruction = Limit(
                        step.Instruction,
                        900,
                        "Review the available event evidence."),
                    ExpectedEvidence = Limit(
                        step.ExpectedEvidence,
                        500,
                        "Verified SmartHouse operational evidence."),
                    StopCondition = Limit(
                        step.StopCondition,
                        500,
                        "Stop when the proposed operation cannot be " +
                        "supported by evidence.")
                })
            .ToArray();

        var recommendations =
            new List<ExecutionRemediationRecommendation>();

        foreach (var item in generated.Recommendations.Take(10))
        {
            var actionCode =
                ExecutionRemediationActionCodes.IsKnown(
                    item.ActionCode)
                    ? item.ActionCode.Trim()
                    : ExecutionRemediationActionCodes
                        .Investigate;

            if (!ExecutionRemediationActionCodes.IsKnown(
                    item.ActionCode))
            {
                adjusted = true;
            }

            var actionPolicy = policy.Find(actionCode);

            var policyAllows =
                actionPolicy?.IsAllowed ??
                !ExecutionRemediationActionCodes
                    .IsSystemOperation(actionCode);

            var recommended =
                item.Recommended &&
                policyAllows;

            if (item.Recommended && !policyAllows)
                adjusted = true;

            if (IsNoHandler(evidence) &&
                actionCode is
                    ExecutionRemediationActionCodes.ReplayHandler or
                    ExecutionRemediationActionCodes.Requeue)
            {
                if (recommended)
                    adjusted = true;

                recommended = false;
            }

            if (actionCode ==
                    ExecutionRemediationActionCodes.Ignore &&
                item.Recommended)
            {
                // Status and AI text alone are not enough to prove
                // that an event is obsolete or unsafe.
                recommended = false;
                adjusted = true;
            }

            recommendations.Add(
                new ExecutionRemediationRecommendation
                {
                    Code = Limit(
                        item.Code,
                        100,
                        $"REC-{recommendations.Count + 1:00}"),
                    Title = Limit(
                        item.Title,
                        200,
                        "Operational recommendation"),
                    Description = Limit(
                        item.Description,
                        800,
                        "Review the supplied operational evidence."),
                    Category = NormalizeCategory(
                        item.Category),
                    Priority = Math.Clamp(
                        item.Priority,
                        1,
                        100),
                    RiskLevel = NormalizeRiskLevel(
                        item.RiskLevel),
                    ActionCode = actionCode,
                    IconCss = ResolveIcon(actionCode),
                    PolicyAllowsAction = policyAllows,
                    AiRecommendsAction = recommended,
                    Reason = Limit(
                        item.Reason,
                        700,
                        actionPolicy?.Reason ??
                        "The recommendation was reconciled with " +
                        "deterministic policy."),
                    ExpectedOutcome = Limit(
                        item.ExpectedOutcome,
                        700,
                        "No outcome can be guaranteed before the " +
                        "operation is executed and audited."),
                    Preconditions = item.Preconditions
                        .Where(value =>
                            !string.IsNullOrWhiteSpace(value))
                        .Select(value =>
                            Limit(value, 300, string.Empty))
                        .Concat(
                            actionPolicy?.Preconditions ?? [])
                        .Where(value =>
                            !string.IsNullOrWhiteSpace(value))
                        .Distinct(
                            StringComparer.OrdinalIgnoreCase)
                        .Take(8)
                        .ToArray(),
                    EvidenceKeys = FilterEvidenceKeys(
                        item.EvidenceKeys,
                        evidenceKeys)
                });
        }

        EnsureMandatoryRecommendations(
            recommendations,
            evidence,
            policy,
            evidenceKeys,
            ref adjusted);

        recommendations = recommendations
            .GroupBy(
                recommendation =>
                    recommendation.ActionCode + "|" +
                    recommendation.Title,
                StringComparer.OrdinalIgnoreCase)
            .Select(group => group.First())
            .OrderByDescending(recommendation =>
                recommendation.AiRecommendsAction)
            .ThenBy(recommendation =>
                recommendation.Priority)
            .Take(10)
            .ToList();

        if (causes.Length == 0 ||
            steps.Length == 0)
        {
            adjusted = true;

            var runbook =
                knowledge.Runbooks.FirstOrDefault();

            if (causes.Length == 0)
                causes = runbook?.LikelyCauses.ToArray() ?? [];

            if (steps.Length == 0)
                steps = runbook?.InvestigationSteps.ToArray() ?? [];
        }

        var confidence = _confidence.Reconcile(
            evidenceConfidence,
            generated.ConfidenceScore);

        var level = _confidence.GetLevel(confidence);

        var status =
            level ==
            ExecutionAiConfidenceLevels.InsufficientEvidence
                ? ExecutionAiAssessmentStatuses
                    .InsufficientEvidence
                : adjusted
                    ? ExecutionAiAssessmentStatuses
                        .ValidationAdjusted
                    : ExecutionAiAssessmentStatuses.Completed;

        return new ExecutionRemediationAssessment
        {
            AssessmentId = assessmentId,
            EventId = evidence.EventId,
            AssessmentStatus = status,
            AssessmentSource =
                providerResponse.ProviderCode,
            Disposition = policy.Disposition,
            PrimaryDiagnosis = Limit(
                generated.PrimaryDiagnosis,
                500,
                knowledge.Runbooks.FirstOrDefault()?.Diagnosis ??
                "The available evidence does not support a specific " +
                "diagnosis."),
            Summary = Limit(
                generated.Summary,
                1500,
                "Review the verified evidence and deterministic action " +
                "policy before intervention."),
            ConfidenceScore = confidence,
            ConfidenceLevel = level,
            ConfidenceRationale = Limit(
                generated.ConfidenceRationale,
                1000,
                BuildConfidenceRationale(
                    evidenceConfidence,
                    generated.ConfidenceScore)),
            Evidence = evidenceItems,
            LikelyCauses = causes,
            InvestigationSteps = steps,
            Recommendations = recommendations,
            ActionPolicies = policy.Actions,
            Uncertainties = BuildUncertainties(
                generated.Uncertainties,
                evidence,
                policy),
            EscalationConditions =
                BuildEscalationConditions(
                    generated.EscalationConditions,
                    knowledge),
            EvidenceFingerprint = evidenceFingerprint,
            WasValidationAdjusted = adjusted,
            ProviderCode = providerResponse.ProviderCode,
            ModelCode = providerResponse.ModelCode,
            PromptVersion = _options.PromptVersion,
            PolicyVersion = policy.PolicyVersion,
            GeneratedAtUtc = generatedAtUtc,
            ValidUntilUtc = generatedAtUtc.AddMinutes(
                Math.Clamp(
                    _options.AssessmentCacheMinutes,
                    1,
                    1440))
        };
    }

    private ExecutionRemediationAssessment BuildFallback(
        Guid assessmentId,
        string fingerprint,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        ExecutionAiKnowledgeContext knowledge,
        IReadOnlyList<ExecutionRemediationEvidenceItem>
            evidenceItems,
        decimal evidenceConfidence,
        ExecutionAiProviderResponse providerResponse,
        DateTime generatedAtUtc)
    {
        var runbook = knowledge.Runbooks.FirstOrDefault()
            ?? new ExecutionOperationalRunbook
            {
                Diagnosis =
                    "The AI provider is unavailable and no specific " +
                    "runbook matched the available evidence."
            };

        var recommendations =
            policy.Actions
                .Where(action =>
                    action.IsRecommendedByPolicy)
                .Select((action, index) =>
                    FromPolicy(action, index + 1))
                .ToList();

        if (recommendations.Count == 0)
        {
            recommendations.Add(
                new ExecutionRemediationRecommendation
                {
                    Code = "FALLBACK-INVESTIGATE",
                    Title = "Review verified operational evidence",
                    Description =
                        "The AI provider is unavailable. Review event " +
                        "status, captured errors, handlers, leases and " +
                        "operation history before intervention.",
                    Category =
                        ExecutionAiRecommendationCategories
                            .Investigation,
                    Priority = 1,
                    RiskLevel =
                        ExecutionAiRiskLevels.Informational,
                    ActionCode =
                        ExecutionRemediationActionCodes
                            .Investigate,
                    IconCss = "e-search",
                    PolicyAllowsAction = true,
                    AiRecommendsAction = true,
                    Reason =
                        "Evidence review is read-only and does not modify " +
                        "the event.",
                    ExpectedOutcome =
                        "The operator establishes whether a safe governed " +
                        "action exists.",
                    EvidenceKeys =
                        evidenceItems.Select(item => item.Key).Take(6)
                            .ToArray()
                });
        }

        var level = _confidence.GetLevel(
            evidenceConfidence);

        return new ExecutionRemediationAssessment
        {
            AssessmentId = assessmentId,
            EventId = evidence.EventId,
            AssessmentStatus =
                level ==
                ExecutionAiConfidenceLevels.InsufficientEvidence
                    ? ExecutionAiAssessmentStatuses
                        .InsufficientEvidence
                    : ExecutionAiAssessmentStatuses
                        .ProviderUnavailable,
            AssessmentSource =
                ExecutionAiProviderCodes
                    .DeterministicFallback,
            Disposition = policy.Disposition,
            PrimaryDiagnosis = Limit(
                runbook.Diagnosis,
                500,
                "A deterministic evidence review is required."),
            Summary =
                "The AI provider was unavailable or returned an invalid " +
                "assessment. SmartHouse is showing policy-controlled " +
                "fallback guidance only.",
            ConfidenceScore = evidenceConfidence,
            ConfidenceLevel = level,
            ConfidenceRationale =
                "Confidence is based only on verified SmartHouse event, " +
                "handler, lease, catalogue and health evidence.",
            Evidence = evidenceItems,
            LikelyCauses = runbook.LikelyCauses,
            InvestigationSteps =
                runbook.InvestigationSteps,
            Recommendations = recommendations,
            ActionPolicies = policy.Actions,
            Uncertainties =
                BuildUncertainties(
                    [],
                    evidence,
                    policy)
                .Append(
                    providerResponse.FailureMessage ??
                    "The AI provider did not return a usable result.")
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray(),
            EscalationConditions =
                runbook.EscalationConditions,
            EvidenceFingerprint = fingerprint,
            WasValidationAdjusted = false,
            ProviderCode =
                ExecutionAiProviderCodes
                    .DeterministicFallback,
            ModelCode = providerResponse.ModelCode,
            PromptVersion = _options.PromptVersion,
            PolicyVersion = policy.PolicyVersion,
            GeneratedAtUtc = generatedAtUtc,
            ValidUntilUtc = generatedAtUtc.AddMinutes(
                Math.Clamp(
                    _options.AssessmentCacheMinutes,
                    1,
                    1440))
        };
    }

    private static void EnsureMandatoryRecommendations(
        ICollection<ExecutionRemediationRecommendation>
            recommendations,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        IReadOnlySet<string> evidenceKeys,
        ref bool adjusted)
    {
        if (IsNoHandler(evidence) &&
            recommendations.All(recommendation =>
                !string.Equals(
                    recommendation.ActionCode,
                    ExecutionRemediationActionCodes
                        .RepairConfiguration,
                    StringComparison.OrdinalIgnoreCase)))
        {
            recommendations.Add(
                new ExecutionRemediationRecommendation
                {
                    Code = "CONFIGURE-HANDLER",
                    Title = "Restore compatible handler registration",
                    Description =
                        $"No registered execution handler currently " +
                        $"accepts '{evidence.EventType}'. Verify the " +
                        "handler service registration, CanHandle mapping, " +
                        "event catalogue and worker deployment before " +
                        "another delivery attempt.",
                    Category =
                        ExecutionAiRecommendationCategories
                            .Configuration,
                    Priority = 1,
                    RiskLevel =
                        ExecutionAiRiskLevels.High,
                    ActionCode =
                        ExecutionRemediationActionCodes
                            .RepairConfiguration,
                    IconCss = "e-settings",
                    PolicyAllowsAction = true,
                    AiRecommendsAction = true,
                    Reason =
                        "The verified error code and handler registry " +
                        "show that no compatible handler was available.",
                    ExpectedOutcome =
                        "A compatible registered handler becomes " +
                        "available for controlled outbox delivery.",
                    Preconditions =
                    [
                        "Verify the exact event-type name.",
                        "Verify one unique IExecutionEventHandler " +
                        "registration.",
                        "Verify the worker is running the corrected build."
                    ],
                     EvidenceKeys = new[]
                    {
                        ExecutionAiEvidenceKeys.EventType,
                        ExecutionAiEvidenceKeys.ErrorCode,
                        ExecutionAiEvidenceKeys.HandlerRegistry
                    }
                    .Where(evidenceKeys.Contains).ToArray()});

            adjusted = true;
        }

        foreach (var action in policy.Actions
                     .Where(action =>
                         action.IsRecommendedByPolicy &&
                         !action.IsSystemOperation))
        {
            if (recommendations.Any(recommendation =>
                    string.Equals(
                        recommendation.ActionCode,
                        action.ActionCode,
                        StringComparison.OrdinalIgnoreCase)))
            {
                continue;
            }

            recommendations.Add(
                FromPolicy(
                    action,
                    recommendations.Count + 1));

            adjusted = true;
        }
    }

    private static ExecutionRemediationRecommendation FromPolicy(
        ExecutionRemediationActionPolicy action,
        int priority) =>
        new()
        {
            Code = $"POLICY-{action.ActionCode}",
            Title = action.DisplayName,
            Description = action.Reason,
            Category =
                ResolveCategory(action.ActionCode),
            Priority = priority,
            RiskLevel = action.RiskLevel,
            ActionCode = action.ActionCode,
            IconCss = ResolveIcon(action.ActionCode),
            PolicyAllowsAction = action.IsAllowed,
            AiRecommendsAction =
                action.IsRecommendedByPolicy,
            Reason = action.Reason,
            ExpectedOutcome =
                action.IsSystemOperation
                    ? "The final result will be determined and audited " +
                      "by the governed backend operation."
                    : "The user gains verified information without " +
                      "changing event state.",
            Preconditions = action.Preconditions
        };

    private static IReadOnlyList<
        ExecutionRemediationEvidenceItem>
        BuildEvidenceItems(
            ExecutionAiEvidencePackage evidence)
    {
        var handlers =
            evidence.HandlerDeliveries.Count == 0
                ? "No handler delivery records"
                : string.Join(
                    "; ",
                    evidence.HandlerDeliveries.Select(handler =>
                        $"{handler.HandlerName}: " +
                        $"{handler.Status}, " +
                        $"{handler.AttemptCount} attempt(s)"));

        var registry =
            evidence.HandlerRegistry.HasRegisteredHandler
                ? string.Join(
                    ", ",
                    evidence.HandlerRegistry
                        .RegisteredHandlerNames)
                : "No compatible registered handler";

        var lease =
            evidence.HasActiveEventLease
                ? $"Active until " +
                  $"{evidence.LockedUntilUtc:O}"
                : evidence.HasExpiredEventLease
                    ? $"Expired at " +
                      $"{evidence.LockedUntilUtc:O}"
                    : "No event lease";

        var health =
            evidence.Health is null
                ? "Unavailable"
                : $"Overall={evidence.Health.OverallStatus}; " +
                  $"Pending={evidence.Health.PendingOutbox}; " +
                  $"Retry={evidence.Health.RetryOutbox}; " +
                  $"DeadLetter={evidence.Health.DeadLetterOutbox}; " +
                  $"ExpiredLeases=" +
                  $"{evidence.Health.ExpiredEventLeases}";

        return
        [
            Evidence(
                ExecutionAiEvidenceKeys.EventType,
                "Event type",
                evidence.EventType),

            Evidence(
                ExecutionAiEvidenceKeys.EventStatus,
                "Event status",
                evidence.EventStatus),

            Evidence(
                ExecutionAiEvidenceKeys.EventAge,
                "Event age",
                $"{evidence.EventAgeMinutes:0.##} minute(s)"),

            Evidence(
                ExecutionAiEvidenceKeys.AttemptCount,
                "Delivery attempts",
                $"{evidence.AttemptCount} of " +
                $"{evidence.MaximumAttempts}"),

            Evidence(
                ExecutionAiEvidenceKeys.ErrorCode,
                "Error code",
                string.IsNullOrWhiteSpace(
                    evidence.LastErrorCode)
                    ? "No event-level error code"
                    : evidence.LastErrorCode),

            Evidence(
                ExecutionAiEvidenceKeys.ErrorDetails,
                "Error details",
                string.IsNullOrWhiteSpace(
                    evidence.LastError)
                    ? "No event-level error details"
                    : evidence.LastError),

            Evidence(
                ExecutionAiEvidenceKeys.EventLease,
                "Event lease",
                lease),

            Evidence(
                ExecutionAiEvidenceKeys.HandlerRegistry,
                "Compatible registered handlers",
                registry),

            Evidence(
                ExecutionAiEvidenceKeys.HandlerDeliveries,
                "Handler delivery evidence",
                handlers),

            Evidence(
                ExecutionAiEvidenceKeys.OperationAudit,
                "Recorded manual operations",
                $"{evidence.Operations.Count} operation(s)"),

            Evidence(
                ExecutionAiEvidenceKeys.SystemHealth,
                "Execution platform health",
                health),

            Evidence(
                ExecutionAiEvidenceKeys.EventCatalogue,
                "Event catalogue",
                evidence.IsKnownEventType
                    ? "Known event type"
                    : "Unknown event type")
        ];
    }

    private static ExecutionRemediationEvidenceItem Evidence(
        string key,
        string label,
        string? value) =>
        new()
        {
            Key = key,
            Label = label,
            Value = Limit(
                value,
                1500,
                "Unavailable"),
            Reliability = "Verified",
            Source = "SmartHouse"
        };

    private static IReadOnlyList<string>
        BuildUncertainties(
            IEnumerable<string> providerItems,
            ExecutionAiEvidencePackage evidence,
            ExecutionRemediationPolicyResult policy)
    {
        var results = providerItems
            .Where(item =>
                !string.IsNullOrWhiteSpace(item))
            .Select(item =>
                Limit(item, 500, string.Empty))
            .Where(item =>
                !string.IsNullOrWhiteSpace(item))
            .ToList();

        results.AddRange(policy.Warnings);
        results.AddRange(evidence.CollectionWarnings);

        if (evidence.Health is null)
        {
            results.Add(
                "Current execution-platform health was unavailable.");
        }

        if (!evidence.HandlerRegistry.InspectionSucceeded)
        {
            results.Add(
                "The current handler registry could not be fully " +
                "verified.");
        }

        return results
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();
    }

    private static IReadOnlyList<string>
        BuildEscalationConditions(
            IEnumerable<string> providerItems,
            ExecutionAiKnowledgeContext knowledge) =>
        providerItems
            .Concat(
                knowledge.Runbooks.SelectMany(runbook =>
                    runbook.EscalationConditions))
            .Where(item =>
                !string.IsNullOrWhiteSpace(item))
            .Select(item =>
                Limit(item, 500, string.Empty))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(12)
            .ToArray();

    private static IReadOnlyList<string> FilterEvidenceKeys(
        IEnumerable<string> candidates,
        IReadOnlySet<string> knownKeys) =>
        candidates
            .Where(value =>
                !string.IsNullOrWhiteSpace(value) &&
                knownKeys.Contains(value.Trim()))
            .Select(value => value.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Take(10)
            .ToArray();

    private static string BuildConfidenceRationale(
        decimal evidenceConfidence,
        decimal providerConfidence) =>
        $"Verified evidence confidence: " +
        $"{evidenceConfidence:P0}. " +
        $"Provider confidence: {providerConfidence:P0}. " +
        "The final score cannot exceed the verified evidence score.";

    private static bool IsNoHandler(
        ExecutionAiEvidencePackage evidence) =>
        string.Equals(
            evidence.LastErrorCode,
            ExecutionOutboxErrorCodes.NoHandler,
            StringComparison.OrdinalIgnoreCase);

    private static string NormalizeCategory(string? value)
    {
        var normalized = value?.Trim();

        return normalized switch
        {
            ExecutionAiRecommendationCategories.Diagnosis =>
                ExecutionAiRecommendationCategories.Diagnosis,
            ExecutionAiRecommendationCategories.Configuration =>
                ExecutionAiRecommendationCategories.Configuration,
            ExecutionAiRecommendationCategories.Recovery =>
                ExecutionAiRecommendationCategories.Recovery,
            ExecutionAiRecommendationCategories.Governance =>
                ExecutionAiRecommendationCategories.Governance,
            ExecutionAiRecommendationCategories.Monitoring =>
                ExecutionAiRecommendationCategories.Monitoring,
            ExecutionAiRecommendationCategories.Escalation =>
                ExecutionAiRecommendationCategories.Escalation,
            ExecutionAiRecommendationCategories.Audit =>
                ExecutionAiRecommendationCategories.Audit,
            _ => ExecutionAiRecommendationCategories.Investigation
        };
    }

    private static string NormalizeRiskLevel(string? value) =>
        value?.Trim().ToLowerInvariant() switch
        {
            "low" => ExecutionAiRiskLevels.Low,
            "moderate" or "medium" =>
                ExecutionAiRiskLevels.Moderate,
            "high" => ExecutionAiRiskLevels.High,
            "critical" => ExecutionAiRiskLevels.Critical,
            _ => ExecutionAiRiskLevels.Informational
        };

    private static string ResolveCategory(string actionCode) =>
        actionCode switch
        {
            ExecutionRemediationActionCodes
                .RepairConfiguration =>
                ExecutionAiRecommendationCategories.Configuration,

            ExecutionRemediationActionCodes.Requeue or
            ExecutionRemediationActionCodes.ReplayHandler or
            ExecutionRemediationActionCodes.ReleaseLease =>
                ExecutionAiRecommendationCategories.Recovery,

            ExecutionRemediationActionCodes.Ignore =>
                ExecutionAiRecommendationCategories.Governance,

            ExecutionRemediationActionCodes.Escalate =>
                ExecutionAiRecommendationCategories.Escalation,

            ExecutionRemediationActionCodes.ReviewAudit =>
                ExecutionAiRecommendationCategories.Audit,

            ExecutionRemediationActionCodes.Wait =>
                ExecutionAiRecommendationCategories.Monitoring,

            _ => ExecutionAiRecommendationCategories.Investigation
        };

    private static string ResolveIcon(string actionCode) =>
        actionCode switch
        {
            ExecutionRemediationActionCodes.Requeue =>
                "e-refresh",

            ExecutionRemediationActionCodes.ReplayHandler =>
                "e-repeat",

            ExecutionRemediationActionCodes.ReleaseLease =>
                "e-unlock",

            ExecutionRemediationActionCodes.Ignore =>
                "e-close",

            ExecutionRemediationActionCodes.Wait =>
                "e-clock",

            ExecutionRemediationActionCodes
                .RepairConfiguration =>
                "e-settings",

            ExecutionRemediationActionCodes.Escalate =>
                "e-warning",

            ExecutionRemediationActionCodes.ReviewAudit =>
                "e-search",

            ExecutionRemediationActionCodes.NoAction =>
                "e-check",

            _ => "e-info"
        };

    private static string Limit(
        string? value,
        int maximum,
        string fallback)
    {
        var normalized = value?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
            return fallback;

        return normalized.Length <= maximum
            ? normalized
            : normalized[..maximum];
    }
}