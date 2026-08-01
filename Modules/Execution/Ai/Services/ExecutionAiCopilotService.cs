using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiCopilotService
    : IExecutionAiCopilotService
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web);

    private readonly IExecutionAiEvidenceCollector
        _evidenceCollector;

    private readonly IExecutionAiEvidenceSanitizer
        _sanitizer;

    private readonly IExecutionRemediationPolicyService
        _policy;

    private readonly IExecutionAiKnowledgeService
        _knowledge;

    private readonly IExecutionAiProvider _provider;

    private readonly IExecutionAiResponseValidator
        _validator;

    private readonly IExecutionAiAssessmentRepository
        _repository;

    private readonly ILogger<ExecutionAiCopilotService> _logger;

    public ExecutionAiCopilotService(
        IExecutionAiEvidenceCollector evidenceCollector,
        IExecutionAiEvidenceSanitizer sanitizer,
        IExecutionRemediationPolicyService policy,
        IExecutionAiKnowledgeService knowledge,
        IExecutionAiProvider provider,
        IExecutionAiResponseValidator validator,
        IExecutionAiAssessmentRepository repository,
        ILogger<ExecutionAiCopilotService> logger)
    {
        _evidenceCollector = evidenceCollector ??
            throw new ArgumentNullException(
                nameof(evidenceCollector));

        _sanitizer = sanitizer ??
            throw new ArgumentNullException(nameof(sanitizer));

        _policy = policy ??
            throw new ArgumentNullException(nameof(policy));

        _knowledge = knowledge ??
            throw new ArgumentNullException(nameof(knowledge));

        _provider = provider ??
            throw new ArgumentNullException(nameof(provider));

        _validator = validator ??
            throw new ArgumentNullException(nameof(validator));

        _repository = repository ??
            throw new ArgumentNullException(nameof(repository));

        _logger = logger ??
            throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ExecutionRemediationAssessment>
        GetAssessmentAsync(
            string databaseCode,
            ExecutionOutboxEventDetails details,
            ExecutionOutboxOperationsActor actor,
            bool forceRefresh = false,
            CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);
        ArgumentNullException.ThrowIfNull(details);
        ArgumentNullException.ThrowIfNull(actor);

        var rawEvidence =
            await _evidenceCollector.CollectAsync(
                databaseCode,
                details,
                actor,
                cancellationToken);

        var evidence = _sanitizer.Sanitize(rawEvidence);

        var policy = _policy.Evaluate(evidence);

        var fingerprint = ComputeFingerprint(
            evidence,
            policy);

        if (!forceRefresh)
        {
            var reusable =
                await _repository.GetReusableAsync(
                    databaseCode,
                    details.EventId,
                    fingerprint,
                    DateTime.UtcNow,
                    cancellationToken);

            if (reusable is not null)
                return reusable;
        }

        var knowledge =
            _knowledge.Retrieve(evidence, policy);

        var request = new ExecutionAiProviderRequest
        {
            RequestId = Guid.NewGuid(),
            Evidence = evidence,
            Policy = policy,
            Knowledge = knowledge,
            PromptVersion = policy.PolicyVersion
        };

        ExecutionAiProviderResponse providerResponse;

        try
        {
            providerResponse =
                await _provider.GenerateAssessmentAsync(
                    request,
                    cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Execution AI provider pipeline failed unexpectedly. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}",
                databaseCode,
                details.EventId);

            providerResponse =
                ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    string.Empty,
                    "EXECUTION_AI.PROVIDER_PIPELINE_FAILURE",
                    "The AI provider pipeline failed. Deterministic " +
                    "guidance is being used.");
        }

        var assessment =
            _validator.ValidateAndBuild(
                Guid.NewGuid(),
                fingerprint,
                evidence,
                policy,
                knowledge,
                providerResponse,
                DateTime.UtcNow);

        try
        {
            await _repository.SaveAsync(
                databaseCode,
                assessment,
                evidence,
                policy,
                actor.UserId,
                cancellationToken);
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (Exception ex)
        {
            // A persistence failure must not remove safe guidance from
            // the user, but it is recorded as an operational failure.
            _logger.LogError(
                ex,
                "Execution AI assessment persistence failed. " +
                "DatabaseCode: {DatabaseCode}, EventId: {EventId}, " +
                "AssessmentId: {AssessmentId}",
                databaseCode,
                details.EventId,
                assessment.AssessmentId);
        }

        return assessment;
    }

    public Task RecordFeedbackAsync(
        string databaseCode,
        ExecutionAiFeedbackCommand command,
        CancellationToken cancellationToken = default) =>
        _repository.SaveFeedbackAsync(
            databaseCode,
            command,
            cancellationToken);

    private static string ComputeFingerprint(
        ExecutionAiEvidencePackage evidence,
        ExecutionRemediationPolicyResult policy)
    {
        var canonical = JsonSerializer.Serialize(
            new
            {
                evidence.EventId,
                evidence.EventType,
                evidence.EventStatus,
                evidence.AttemptCount,
                evidence.MaximumAttempts,
                evidence.AvailableAtUtc,
                evidence.LastAttemptAtUtc,
                evidence.LockedUntilUtc,
                evidence.LastErrorCode,
                evidence.LastError,
                evidence.IsKnownEventType,
                Registry = new
                {
                    evidence.HandlerRegistry
                        .InspectionSucceeded,
                    evidence.HandlerRegistry
                        .HasRegisteredHandler,
                    Names = evidence.HandlerRegistry
                        .RegisteredHandlerNames
                        .OrderBy(
                            value => value,
                            StringComparer.OrdinalIgnoreCase)
                },
                Handlers = evidence.HandlerDeliveries
                    .OrderBy(handler => handler.HandlerName)
                    .Select(handler => new
                    {
                        handler.HandlerName,
                        handler.Status,
                        handler.AttemptCount,
                        handler.LastAttemptAtUtc,
                        handler.CompletedAtUtc,
                        handler.LockedUntilUtc,
                        handler.ErrorCode,
                        handler.Error
                    }),
                Operations = evidence.Operations
                    .OrderBy(operation =>
                        operation.CreatedAtUtc)
                    .Select(operation => new
                    {
                        operation.OperationId,
                        operation.OperationType,
                        operation.Status,
                        operation.ResultingStatus,
                        operation.ErrorCode,
                        operation.CreatedAtUtc
                    }),
                policy.PolicyVersion,
                PolicyActions = policy.Actions
                    .OrderBy(action => action.ActionCode)
                    .Select(action => new
                    {
                        action.ActionCode,
                        action.IsAllowed,
                        action.IsRecommendedByPolicy
                    })
            },
            JsonOptions);

        return Convert.ToHexString(
            SHA256.HashData(
                Encoding.UTF8.GetBytes(canonical)));
    }
}