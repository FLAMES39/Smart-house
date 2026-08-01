using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Outbox.Constants;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiKnowledgeService
    : IExecutionAiKnowledgeService
{
    private static readonly IReadOnlyDictionary<
        string,
        ExecutionOperationalRunbook> ErrorRunbooks =
        BuildRunbooks();

    public ExecutionAiKnowledgeContext Retrieve(
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy)
    {
        ArgumentNullException.ThrowIfNull(evidence);
        ArgumentNullException.ThrowIfNull(policy);

        var runbooks = new List<ExecutionOperationalRunbook>();

        if (!string.IsNullOrWhiteSpace(
                evidence.LastErrorCode) &&
            ErrorRunbooks.TryGetValue(
                evidence.LastErrorCode.Trim(),
                out var eventRunbook))
        {
            runbooks.Add(eventRunbook);
        }

        foreach (var handlerError in evidence.HandlerDeliveries
                     .Where(handler =>
                         !string.IsNullOrWhiteSpace(
                             handler.ErrorCode))
                     .Select(handler => handler.ErrorCode!)
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            if (!ErrorRunbooks.TryGetValue(
                    handlerError.Trim(),
                    out var handlerRunbook))
            {
                continue;
            }

            if (runbooks.All(existing =>
                    !string.Equals(
                        existing.Code,
                        handlerRunbook.Code,
                        StringComparison.OrdinalIgnoreCase)))
            {
                runbooks.Add(handlerRunbook);
            }
        }

        if (runbooks.Count == 0)
            runbooks.Add(BuildGenericRunbook(evidence));

        return new ExecutionAiKnowledgeContext
        {
            Runbooks = runbooks.Take(5).ToArray(),
            SafetyRules =
            [
                "Never claim an operation succeeded unless the recorded " +
                "operation result confirms success.",

                "Never recommend handler replay when no failed, retrying, " +
                "or dead-letter handler delivery exists.",

                "Never recommend lease release while the lease is active.",

                "Never recommend ignore from event status alone.",

                "Prefer evidence review and configuration correction over " +
                "repeating an operation with the same unresolved cause.",

                "When evidence is incomplete or conflicting, state the " +
                "uncertainty and recommend escalation rather than guessing."
            ]
        };
    }

    private static IReadOnlyDictionary<
        string,
        ExecutionOperationalRunbook> BuildRunbooks()
    {
        var runbooks =
            new Dictionary<string, ExecutionOperationalRunbook>(
                StringComparer.OrdinalIgnoreCase);

        runbooks[ExecutionOutboxErrorCodes.NoHandler] =
            new ExecutionOperationalRunbook
            {
                Code = ExecutionOutboxErrorCodes.NoHandler,
                Diagnosis =
                    "No registered execution-event handler accepted the " +
                    "event type.",
                LikelyCauses =
                [
                    Cause(
                        "Handler service not registered",
                        "The expected IExecutionEventHandler may be absent " +
                        "from dependency injection.",
                        ExecutionAiEvidenceKeys.ErrorCode,
                        ExecutionAiEvidenceKeys.HandlerRegistry),

                    Cause(
                        "CanHandle mapping does not include the event",
                        "A handler may be registered but may return false " +
                        "for the current event type.",
                        ExecutionAiEvidenceKeys.EventType,
                        ExecutionAiEvidenceKeys.HandlerRegistry),

                    Cause(
                        "Deployment version mismatch",
                        "The worker processing the outbox may be running a " +
                        "version that predates the event or handler.",
                        ExecutionAiEvidenceKeys.EventType,
                        ExecutionAiEvidenceKeys.ErrorDetails)
                ],
                InvestigationSteps =
                [
                    Step(
                        1,
                        "Inspect the current handler registry",
                        "Confirm whether a registered handler reports that " +
                        "it can handle the exact event type.",
                        "At least one unique handler name should be returned.",
                        "Stop manual replay when no compatible handler exists."),

                    Step(
                        2,
                        "Verify dependency-injection registration",
                        "Review the execution integration and outbox service " +
                        "registrations for the expected handler.",
                        "The handler must be registered as " +
                        "IExecutionEventHandler.",
                        "Do not retry until registration is corrected."),

                    Step(
                        3,
                        "Verify event-name matching",
                        "Compare the event type with the handler's CanHandle " +
                        "mapping and event catalogue.",
                        "The names must match using the intended comparison.",
                        "Escalate when the event is unsupported."),

                    Step(
                        4,
                        "Verify worker deployment",
                        "Confirm that the process consuming the outbox has the " +
                        "correct application version and startup registrations.",
                        "Startup validation should show the handler registration.",
                        "Restart or redeploy only through approved operations.")
                ],
                EscalationConditions =
                [
                    "No compatible handler exists in the deployed build.",
                    "The event type is absent from the event catalogue.",
                    "Different application instances expose different " +
                    "handler registries.",
                    "The failure continues after registration is corrected."
                ]
            };

        runbooks[ExecutionOutboxErrorCodes.InvalidEnvelope] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.InvalidEnvelope,
                "The stored outbox envelope does not satisfy the required " +
                "execution-event contract.",
                "Inspect event identity, event type, correlation ID, schema " +
                "version and required envelope fields.");

        runbooks[ExecutionOutboxErrorCodes.InvalidPayloadJson] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.InvalidPayloadJson,
                "The event payload could not be parsed as valid JSON.",
                "Inspect the originating serializer and the stored payload. " +
                "Do not repeatedly retry an unchanged invalid payload.");

        runbooks[
            ExecutionOutboxErrorCodes.UnsupportedSchemaVersion] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.UnsupportedSchemaVersion,
                "The event schema version is not supported by the current " +
                "consumer.",
                "Verify producer and consumer deployment compatibility and " +
                "supported schema-version mappings.");

        runbooks[ExecutionOutboxErrorCodes.DuplicateHandlerName] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.DuplicateHandlerName,
                "Two or more registered handlers expose the same handler " +
                "name.",
                "Correct the duplicate handler names before resuming event " +
                "routing.");

        runbooks[ExecutionOutboxErrorCodes.HandlerBusy] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.HandlerBusy,
                "A compatible handler already owns an active processing " +
                "lease for this event.",
                "Inspect the handler lease and wait while it remains valid. " +
                "Release only after verified expiry.");

        runbooks[ExecutionOutboxErrorCodes.HandlerFailed] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.HandlerFailed,
                "An execution handler threw an unclassified failure.",
                "Inspect the specific handler error and dependency health. " +
                "Replay only the failed handler after resolving the cause.");

        runbooks[ExecutionOutboxErrorCodes.EventLeaseLost] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.EventLeaseLost,
                "The event worker lost ownership of the event lease.",
                "Inspect worker health, lease duration and competing workers " +
                "before another attempt.");

        runbooks[ExecutionOutboxErrorCodes.DispatcherLeaseLost] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.DispatcherLeaseLost,
                "The dispatcher lost its distributed processing lease.",
                "Inspect dispatcher concurrency, database connectivity and " +
                "lease timing.");

        runbooks[ExecutionOutboxErrorCodes.WorkerShutdown] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.WorkerShutdown,
                "Processing was cancelled because the worker stopped.",
                "Confirm whether shutdown was expected and allow controlled " +
                "retry after the worker becomes healthy.");

        runbooks[
            ExecutionOutboxErrorCodes.MaximumAttemptsExceeded] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.MaximumAttemptsExceeded,
                "The event exhausted its configured delivery attempts.",
                "Perform root-cause review before any requeue or ignore " +
                "decision.");

        runbooks[
            ExecutionOutboxErrorCodes.ExpiredLeaseRecovered] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.ExpiredLeaseRecovered,
                "The system recovered an expired event or handler lease.",
                "Confirm the previous worker is no longer active and monitor " +
                "the next controlled attempt.");

        runbooks[ExecutionOutboxErrorCodes.UnexpectedFailure] =
            SimpleRunbook(
                ExecutionOutboxErrorCodes.UnexpectedFailure,
                "The outbox pipeline captured an unexpected failure.",
                "Review the sanitized error, server correlation logs and " +
                "affected handler before retrying.");

        return runbooks;
    }

    private static ExecutionOperationalRunbook
        BuildGenericRunbook(
            ExecutionAiEvidencePackage evidence) =>
        new()
        {
            Code = "OUTBOX.GENERIC_INVESTIGATION",
            Diagnosis =
                "The available evidence does not map to a specific " +
                "registered outbox runbook.",
            LikelyCauses =
            [
                Cause(
                    "Unclassified operational condition",
                    "The status or error code is not specific enough to " +
                    "determine one root cause.",
                    ExecutionAiEvidenceKeys.EventStatus,
                    ExecutionAiEvidenceKeys.ErrorCode)
            ],
            InvestigationSteps =
            [
                Step(
                    1,
                    "Review event and handler evidence",
                    "Compare event status, attempt count, leases, handler " +
                    "deliveries and captured errors.",
                    "Identify a verified failure boundary.",
                    "Do not perform a mutation when the evidence remains " +
                    "inconclusive."),

                Step(
                    2,
                    "Review recent operations",
                    "Confirm whether a previous manual operation changed the " +
                    "event state.",
                    "The operation audit should explain prior intervention.",
                    "Escalate when audit evidence conflicts with current state.")
            ],
            EscalationConditions =
            [
                "The event type or status is unknown.",
                "Required error or handler evidence is absent.",
                "Evidence sources conflict."
            ]
        };

    private static ExecutionOperationalRunbook SimpleRunbook(
        string code,
        string diagnosis,
        string investigation) =>
        new()
        {
            Code = code,
            Diagnosis = diagnosis,
            LikelyCauses =
            [
                Cause(
                    "Review the captured technical evidence",
                    diagnosis,
                    ExecutionAiEvidenceKeys.ErrorCode,
                    ExecutionAiEvidenceKeys.ErrorDetails)
            ],
            InvestigationSteps =
            [
                Step(
                    1,
                    "Review the failure evidence",
                    investigation,
                    "The cause should be supported by event, handler, lease, " +
                    "or deployment evidence.",
                    "Do not perform a modifying action while the cause is " +
                    "unresolved."),

                Step(
                    2,
                    "Validate the proposed recovery",
                    "Compare the proposed action with the deterministic action " +
                    "policy and completed delivery evidence.",
                    "Only policy-allowed actions should remain available.",
                    "Escalate when safe recovery cannot be proven.")
            ],
            EscalationConditions =
            [
                "The same failure repeats after the identified cause is fixed.",
                "Recovery could duplicate a completed business operation.",
                "The event affects critical project execution."
            ]
        };

    private static ExecutionAiLikelyCause Cause(
        string title,
        string explanation,
        params string[] evidenceKeys) =>
        new()
        {
            Title = title,
            Explanation = explanation,
            EvidenceKeys = evidenceKeys
        };

    private static ExecutionAiInvestigationStep Step(
        int sequence,
        string title,
        string instruction,
        string expectedEvidence,
        string stopCondition) =>
        new()
        {
            Sequence = sequence,
            Title = title,
            Instruction = instruction,
            ExpectedEvidence = expectedEvidence,
            StopCondition = stopCondition
        };
}