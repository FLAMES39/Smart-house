using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Ai.Options;
using SmartHouse.Modules.Execution.Outbox.Constants;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionRemediationPolicyService
    : IExecutionRemediationPolicyService
{
    private readonly ExecutionAiOptions _options;

    public ExecutionRemediationPolicyService(
        IOptions<ExecutionAiOptions> options)
    {
        _options = options?.Value ??
            throw new ArgumentNullException(nameof(options));
    }

    public ExecutionRemediationPolicyResult Evaluate(
        ExecutionAiEvidencePackage evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        var status = Normalize(evidence.EventStatus);

        var isDeadLetter = status == "deadletter";
        var isRetry = status == "retry";
        var isPending = status == "pending";
        var isProcessing = status == "processing";

        var isCompleted =
            status is "published" or "processed" or "completed";

        var isIgnored = status == "ignored";

        var replayHandlers = evidence.HandlerDeliveries
            .Where(IsReplayEligible)
            .ToArray();

        var noHandlerError = EqualsCode(
            evidence.LastErrorCode,
            ExecutionOutboxErrorCodes.NoHandler);

        var maximumAttemptsReached =
            evidence.AttemptCount >= evidence.MaximumAttempts ||
            EqualsCode(
                evidence.LastErrorCode,
                ExecutionOutboxErrorCodes
                    .MaximumAttemptsExceeded);

        var actions =
            new List<ExecutionRemediationActionPolicy>();

        actions.Add(Action(
            ExecutionRemediationActionCodes.Requeue,
            "Requeue",
            isSystemOperation: true,
            isAllowed:
                isDeadLetter &&
                !evidence.HasActiveEventLease,
            isRecommended:
                isDeadLetter &&
                !noHandlerError &&
                !evidence.HasActiveEventLease,
            riskLevel: ExecutionAiRiskLevels.High,
            reason:
                isDeadLetter
                    ? noHandlerError
                        ? "Requeueing is technically available, but it " +
                          "should not be recommended until a compatible " +
                          "handler is registered."
                        : "The event is dead-lettered and does not hold " +
                          "an active event lease."
                    : "Only dead-letter events can be requeued.",
            preconditions:
            [
                "Confirm the original cause has been corrected.",
                "Confirm full event processing will not duplicate " +
                "already completed business effects.",
                "Provide an audited operational justification."
            ]));

        actions.Add(Action(
            ExecutionRemediationActionCodes.ReplayHandler,
            "Replay handler",
            isSystemOperation: true,
            isAllowed:
                (isRetry || isDeadLetter) &&
                replayHandlers.Length > 0 &&
                !evidence.HasActiveEventLease,
            isRecommended:
                (isRetry || isDeadLetter) &&
                replayHandlers.Length > 0 &&
                !noHandlerError &&
                !evidence.HasActiveEventLease,
            riskLevel: ExecutionAiRiskLevels.Moderate,
            reason:
                replayHandlers.Length > 0
                    ? "At least one failed, retrying, or dead-letter " +
                      "handler delivery exists."
                    : "No handler delivery is currently eligible for " +
                      "manual replay.",
            preconditions:
            [
                "Select only a failed, retrying, or dead-letter handler.",
                "Do not replay handlers that already completed.",
                "Confirm the handler failure cause has been corrected."
            ]));

        actions.Add(Action(
            ExecutionRemediationActionCodes.ReleaseLease,
            "Release expired lease",
            isSystemOperation: true,
            isAllowed:
                isProcessing &&
                evidence.HasExpiredEventLease,
            isRecommended:
                isProcessing &&
                evidence.HasExpiredEventLease,
            riskLevel: ExecutionAiRiskLevels.High,
            reason:
                evidence.HasExpiredEventLease
                    ? "The event is marked as processing and its lease " +
                      "has expired."
                    : "A lease can only be released after it expires.",
            preconditions:
            [
                "Confirm no active worker still owns the operation.",
                "Confirm the recorded lease timestamp is authoritative.",
                "Monitor the event after release."
            ]));

        actions.Add(Action(
            ExecutionRemediationActionCodes.Ignore,
            "Ignore event",
            isSystemOperation: true,
            isAllowed:
                (isDeadLetter || isRetry) &&
                !evidence.HasActiveEventLease,
            isRecommended: false,
            riskLevel: ExecutionAiRiskLevels.Critical,
            reason:
                isDeadLetter || isRetry
                    ? "Ignoring is permitted only as a governed " +
                      "operator decision and is never recommended from " +
                      "status alone."
                    : "The current event state cannot be ignored.",
            preconditions:
            [
                "Prove that the event is obsolete, duplicated, or unsafe.",
                "Assess the business impact of permanently stopping delivery.",
                "Record explicit evidence and justification."
            ]));

        actions.Add(Action(
            ExecutionRemediationActionCodes.Wait,
            "Wait for automatic processing",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended:
                isPending &&
                evidence.EventAgeMinutes <
                _options.PendingStaleMinutes ||
                isProcessing &&
                evidence.HasActiveEventLease,
            riskLevel: ExecutionAiRiskLevels.Low,
            reason:
                isPending
                    ? "Pending events are normally controlled by the " +
                      "outbox dispatcher."
                    : "An active processing lease should not be " +
                      "interrupted.",
            preconditions: []));

        actions.Add(Action(
            ExecutionRemediationActionCodes
                .RepairConfiguration,
            "Repair configuration",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended:
                noHandlerError ||
                !evidence.HandlerRegistry.HasRegisteredHandler,
            riskLevel: ExecutionAiRiskLevels.Moderate,
            reason:
                noHandlerError
                    ? "The event failed because no compatible execution " +
                      "handler was available."
                    : "No compatible registered handler was discovered.",
            preconditions: []));

        actions.Add(Action(
            ExecutionRemediationActionCodes.Investigate,
            "Investigate evidence",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended:
                isRetry ||
                isDeadLetter ||
                maximumAttemptsReached ||
                !evidence.IsKnownEventType,
            riskLevel: ExecutionAiRiskLevels.Informational,
            reason:
                "Evidence review does not modify the execution event.",
            preconditions: []));

        actions.Add(Action(
            ExecutionRemediationActionCodes.Escalate,
            "Escalate",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended:
                maximumAttemptsReached ||
                !evidence.IsKnownEventType ||
                !evidence.HandlerRegistry.InspectionSucceeded,
            riskLevel: ExecutionAiRiskLevels.Moderate,
            reason:
                "Escalation is appropriate when evidence, registration, " +
                "or repeated failure requires technical ownership.",
            preconditions: []));

        actions.Add(Action(
            ExecutionRemediationActionCodes.ReviewAudit,
            "Review audit history",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended:
                evidence.Operations.Count > 0 ||
                isCompleted ||
                isIgnored,
            riskLevel: ExecutionAiRiskLevels.Informational,
            reason:
                "Audit review is read-only and preserves the event.",
            preconditions: []));

        actions.Add(Action(
            ExecutionRemediationActionCodes.NoAction,
            "No operational action",
            isSystemOperation: false,
            isAllowed: true,
            isRecommended: isCompleted || isIgnored,
            riskLevel: ExecutionAiRiskLevels.Informational,
            reason:
                isCompleted
                    ? "The event completed successfully."
                    : isIgnored
                        ? "The event is retained as an immutable " +
                          "governance record."
                        : "No terminal no-action condition was identified.",
            preconditions: []));

        var warnings = BuildWarnings(
            evidence,
            noHandlerError,
            maximumAttemptsReached);

        return new ExecutionRemediationPolicyResult
        {
            PolicyVersion = _options.PolicyVersion,
            Disposition = DetermineDisposition(
                evidence,
                actions,
                noHandlerError,
                isCompleted,
                isIgnored,
                isPending,
                isProcessing),
            Actions = actions,
            Warnings = warnings
        };
    }

    private static string DetermineDisposition(
        ExecutionAiEvidencePackage evidence,
        IReadOnlyCollection<ExecutionRemediationActionPolicy>
            actions,
        bool noHandlerError,
        bool isCompleted,
        bool isIgnored,
        bool isPending,
        bool isProcessing)
    {
        if (isCompleted)
            return ExecutionAiDispositionCodes.NoActionRequired;

        if (isIgnored)
            return ExecutionAiDispositionCodes.ReadOnly;

        if (noHandlerError ||
            !evidence.HandlerRegistry.HasRegisteredHandler)
        {
            return ExecutionAiDispositionCodes
                .ConfigurationRequired;
        }

        if (isPending ||
            isProcessing && evidence.HasActiveEventLease)
        {
            return ExecutionAiDispositionCodes
                .AwaitAutomaticProcessing;
        }

        if (actions.Any(action =>
                action.IsSystemOperation &&
                action.IsAllowed))
        {
            return ExecutionAiDispositionCodes
                .OperatorActionAvailable;
        }

        if (!evidence.IsKnownEventType)
        {
            return ExecutionAiDispositionCodes
                .UnsafeToProceed;
        }

        return ExecutionAiDispositionCodes
            .OperatorReviewRequired;
    }

    private static IReadOnlyList<string> BuildWarnings(
        ExecutionAiEvidencePackage evidence,
        bool noHandlerError,
        bool maximumAttemptsReached)
    {
        var warnings = new List<string>();

        warnings.AddRange(evidence.CollectionWarnings);

        if (!evidence.IsKnownEventType)
        {
            warnings.Add(
                "The event type is not present in the execution event " +
                "catalogue.");
        }

        if (noHandlerError &&
            evidence.HandlerRegistry.HasRegisteredHandler)
        {
            warnings.Add(
                "The stored failure says no handler was available, but " +
                "the current process now contains a compatible handler. " +
                "The deployment may have changed after the failure.");
        }

        if (noHandlerError &&
            !evidence.HandlerRegistry.HasRegisteredHandler)
        {
            warnings.Add(
                "No compatible handler is currently registered for this " +
                "event type.");
        }

        if (maximumAttemptsReached)
        {
            warnings.Add(
                "The configured maximum delivery-attempt threshold has " +
                "been reached or reported.");
        }

        if (Normalize(evidence.EventStatus) is
                "retry" or "deadletter" &&
            string.IsNullOrWhiteSpace(
                evidence.LastErrorCode) &&
            string.IsNullOrWhiteSpace(
                evidence.LastError))
        {
            warnings.Add(
                "The event is in a failure state, but no event-level " +
                "error evidence was captured.");
        }

        return warnings;
    }

    private static ExecutionRemediationActionPolicy Action(
        string code,
        string name,
        bool isSystemOperation,
        bool isAllowed,
        bool isRecommended,
        string riskLevel,
        string reason,
        IReadOnlyList<string> preconditions) =>
        new()
        {
            ActionCode = code,
            DisplayName = name,
            IsSystemOperation = isSystemOperation,
            IsAllowed = isAllowed,
            IsRecommendedByPolicy =
                isAllowed && isRecommended,
            RequiresOperatorConfirmation =
                isSystemOperation,
            RiskLevel = riskLevel,
            Reason = reason,
            Preconditions = preconditions
        };

    private static bool IsReplayEligible(
        ExecutionAiHandlerEvidence handler) =>
        Normalize(handler.Status) is
            "failed" or "retry" or "deadletter";

    private static bool EqualsCode(
        string? current,
        string expected) =>
        string.Equals(
            current?.Trim(),
            expected,
            StringComparison.OrdinalIgnoreCase);

    private static string Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() ?? string.Empty;
}