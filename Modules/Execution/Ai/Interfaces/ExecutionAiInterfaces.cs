using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;

namespace SmartHouse.Modules.Execution.Ai.Interfaces;

public interface IExecutionAiCopilotService
{
    Task<ExecutionRemediationAssessment> GetAssessmentAsync(
        string databaseCode,
        ExecutionOutboxEventDetails details,
        ExecutionOutboxOperationsActor actor,
        bool forceRefresh = false,
        CancellationToken cancellationToken = default);

    Task RecordFeedbackAsync(
        string databaseCode,
        ExecutionAiFeedbackCommand command,
        CancellationToken cancellationToken = default);
}

public interface IExecutionAiEvidenceCollector
{
    Task<ExecutionAiEvidencePackage> CollectAsync(
        string databaseCode,
        ExecutionOutboxEventDetails details,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default);
}

public interface IExecutionAiEvidenceSanitizer
{
    ExecutionAiEvidencePackage Sanitize(
        ExecutionAiEvidencePackage evidence);
}

public interface IExecutionHandlerRegistryInspector
{
    ExecutionHandlerRegistrySnapshot Inspect(string eventType);
}

public interface IExecutionRemediationPolicyService
{
    ExecutionRemediationPolicyResult Evaluate(
        ExecutionAiEvidencePackage evidence);
}

public interface IExecutionAiKnowledgeService
{
    ExecutionAiKnowledgeContext Retrieve(
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy);
}

public interface IExecutionAiProvider
{
    Task<ExecutionAiProviderResponse> GenerateAssessmentAsync(
        ExecutionAiProviderRequest request,
        CancellationToken cancellationToken = default);
}

public interface IExecutionAiConfidenceService
{
    decimal CalculateEvidenceConfidence(
        ExecutionAiEvidencePackage evidence);

    decimal Reconcile(
        decimal evidenceConfidence,
        decimal providerConfidence);

    string GetLevel(decimal confidence);
}

public interface IExecutionAiResponseValidator
{
    ExecutionRemediationAssessment ValidateAndBuild(
        Guid assessmentId,
        string evidenceFingerprint,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        ExecutionAiKnowledgeContext knowledge,
        ExecutionAiProviderResponse providerResponse,
        DateTime generatedAtUtc);
}

public interface IExecutionAiAssessmentRepository
{
    Task<ExecutionRemediationAssessment?> GetReusableAsync(
        string databaseCode,
        Guid eventId,
        string evidenceFingerprint,
        DateTime nowUtc,
        CancellationToken cancellationToken = default);

    Task SaveAsync(
        string databaseCode,
        ExecutionRemediationAssessment assessment,
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy,
        string requestedByUserId,
        CancellationToken cancellationToken = default);

    Task SaveFeedbackAsync(
        string databaseCode,
        ExecutionAiFeedbackCommand command,
        CancellationToken cancellationToken = default);
}