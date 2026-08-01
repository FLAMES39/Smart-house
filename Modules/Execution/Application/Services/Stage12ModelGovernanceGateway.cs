using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Execution.Intelligence.Services;
using System.Collections.ObjectModel;
using System.Text.RegularExpressions;

namespace SmartHouse.Modules.Execution.Application.Services;

public sealed class Stage12ModelGovernanceGateway
    : IStage12ModelGovernanceGateway
{
    private const int MinimumCommentLength = 10;
    private const int MaximumCommentLength = 2000;

    private readonly IExecutionModelRegistryRepository _registryRepository;
    private readonly IExecutionModelMetricRepository _metricRepository;
    private readonly IExecutionModelRegistryService _registryService;
    private readonly IModelGovernanceWorkflowService _workflowService;
    private readonly IExecutionIntelligenceAccessEvaluator _access;
    private readonly ICurrentExecutionActor _currentActor;
    private readonly ExecutionIntelligenceOptions _options;
    private readonly ILogger<Stage12ModelGovernanceGateway> _logger;

    public Stage12ModelGovernanceGateway(
        IExecutionModelRegistryRepository registryRepository,
        IExecutionModelMetricRepository metricRepository,
        IExecutionModelRegistryService registryService,
        IModelGovernanceWorkflowService workflowService,
        IExecutionIntelligenceAccessEvaluator access,
        ICurrentExecutionActor currentActor,
        IOptions<ExecutionIntelligenceOptions> options,
        ILogger<Stage12ModelGovernanceGateway> logger)
    {
        _registryRepository = registryRepository
            ?? throw new ArgumentNullException(nameof(registryRepository));
        _metricRepository = metricRepository
            ?? throw new ArgumentNullException(nameof(metricRepository));
        _registryService = registryService
            ?? throw new ArgumentNullException(nameof(registryService));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
        _currentActor = currentActor
            ?? throw new ArgumentNullException(nameof(currentActor));
        _options = options?.Value
            ?? throw new ArgumentNullException(nameof(options));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<ModelGovernanceRow>> GetModelsAsync(
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentActor.GetAsync(cancellationToken);

        await _access.DemandViewAsync(
            actor.DatabaseCode,
            projectCode: null,
            cancellationToken);

        var models = await _registryRepository.GetVersionsAsync(
            actor.DatabaseCode,
            _options.DefaultModelCode,
            cancellationToken);

        if (models.Count == 0)
            return Array.Empty<ModelGovernanceRow>();

        var metrics = await _metricRepository.GetLatestAsync(
            actor.DatabaseCode,
            models.Select(model => model.ModelVersionId).ToArray(),
            cancellationToken);

        var metricsByModel = metrics
            .GroupBy(metric => metric.ModelVersionId)
            .ToDictionary(group => group.Key, group => group.ToArray());

        return models
            .Select(model =>
            {
                metricsByModel.TryGetValue(
                    model.ModelVersionId,
                    out var modelMetrics);

                return Map(
                    model,
                    modelMetrics ?? Array.Empty<ModelEvaluationMetric>());
            })
            .OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => row.CreatedAtUtc)
            .ThenByDescending(row => row.Version, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<ModelVersionEditorData?> GetVersionEditorAsync(
        Guid baseModelVersionId,
        CancellationToken cancellationToken = default)
    {
        if (baseModelVersionId == Guid.Empty)
            return null;

        var actor = await _currentActor.GetAsync(cancellationToken);
        await _access.DemandViewAsync(
            actor.DatabaseCode,
            projectCode: null,
            cancellationToken);

        var model = await _registryRepository.GetByIdAsync(
            actor.DatabaseCode,
            baseModelVersionId,
            cancellationToken);

        if (model is null)
            return null;

        return new ModelVersionEditorData
        {
            BaseModelVersionId = model.ModelVersionId,
            ModelCode = model.ModelCode,
            BaseVersion = model.Version,
            BaseStatus = model.Status,
            FeatureSchemaVersion = model.FeatureSchemaVersion,
            Algorithm = model.Algorithm,
            Weights = model.Weights
                .OrderByDescending(pair => pair.Value)
                .ThenBy(pair => pair.Key, StringComparer.OrdinalIgnoreCase)
                .Select(pair => new ModelWeightEditorRow
                {
                    FeatureCode = pair.Key,
                    DisplayName = ToDisplayName(pair.Key),
                    BaseWeight = pair.Value,
                    NewWeight = pair.Value
                })
                .ToArray(),
            ModerateThreshold = model.ModerateThreshold,
            HighThreshold = model.HighThreshold,
            CriticalThreshold = model.CriticalThreshold,
            EffectiveFromUtc = model.EffectiveFromUtc,
            EffectiveToUtc = model.EffectiveToUtc,
            BaseRowVersion = model.RowVersion
        };
    }

    public Task<ModelGovernanceWorkflowPreview> GetWorkflowPreviewAsync(
        CancellationToken cancellationToken = default) =>
        _workflowService.GetWorkflowPreviewAsync(cancellationToken);

    public async Task<ModelVersionCreationFeedback> CreateVersionAsync(
        CreateModelVersionWorkspaceRequest request,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var validation = ValidateCreation(request);
        if (validation is not null)
            return validation;

        var actor = await _currentActor.GetAsync(cancellationToken);
        await _access.DemandAdminAsync(actor.DatabaseCode, cancellationToken);

        var baseModel = await _registryRepository.GetByIdAsync(
            actor.DatabaseCode,
            request.BaseModelVersionId,
            cancellationToken);

        if (baseModel is null)
        {
            return FailureCreation(
                "BaseModelNotFound",
                "The selected base model version was not found.");
        }

        var newVersion = request.NewVersion.Trim();

        if (await _registryRepository.VersionExistsAsync(
                actor.DatabaseCode,
                baseModel.ModelCode,
                newVersion,
                cancellationToken))
        {
            return FailureCreation(
                "VersionAlreadyExists",
                $"Version '{newVersion}' already exists for model '{baseModel.ModelCode}'.");
        }

        var weights = request.Weights.ToDictionary(
            row => row.FeatureCode.Trim(),
            row => row.NewWeight,
            StringComparer.OrdinalIgnoreCase);

        var definition = baseModel with
        {
            ModelVersionId = Guid.NewGuid(),
            Version = newVersion,
            Status = "Draft",
            FeatureSchemaVersion = request.FeatureSchemaVersion.Trim(),
            Algorithm = request.Algorithm.Trim(),
            Weights = new ReadOnlyDictionary<string, decimal>(weights),
            ModerateThreshold = request.ModerateThreshold,
            HighThreshold = request.HighThreshold,
            CriticalThreshold = request.CriticalThreshold,
            EffectiveFromUtc = EnsureUtc(request.EffectiveFromUtc),
            EffectiveToUtc = request.EffectiveToUtc.HasValue
                ? EnsureUtc(request.EffectiveToUtc.Value)
                : null,
            Checksum = string.Empty,
            CreatedAtUtc = default,
            ApprovedAtUtc = null,
            RowVersion = 0
        };

        try
        {
            var modelVersionId = await _registryService.CreateDraftAsync(
                actor.DatabaseCode,
                definition,
                request.Justification.Trim(),
                cancellationToken);

            if (!request.SubmitForApproval)
            {
                return new ModelVersionCreationFeedback
                {
                    Succeeded = true,
                    Code = "DraftCreated",
                    Message = $"Model version '{newVersion}' was created as Draft.",
                    ModelVersionId = modelVersionId
                };
            }

            var submission = await _workflowService.SubmitAsync(
                new ModelApprovalSubmissionCommand
                {
                    CommandId = Guid.NewGuid(),
                    DatabaseCode = actor.DatabaseCode,
                    ModelVersionId = modelVersionId,
                    ExpectedModelRowVersion = 1,
                    Comment = request.Justification.Trim()
                },
                cancellationToken);

            return new ModelVersionCreationFeedback
            {
                Succeeded = submission.Succeeded,
                Code = submission.ResultCode,
                Message = submission.Message,
                ModelVersionId = modelVersionId,
                RequestNo = submission.RequestNo,
                IsConcurrencyConflict = submission.IsConcurrencyConflict
            };
        }
        catch (ArgumentException ex)
        {
            return FailureCreation("ValidationFailed", ex.Message);
        }
        catch (ExecutionModelConcurrencyException ex)
        {
            return new ModelVersionCreationFeedback
            {
                Succeeded = false,
                Code = "ConcurrencyConflict",
                Message = ex.Message,
                IsConcurrencyConflict = true
            };
        }
    }

    public async Task<CommandFeedback> SubmitForApprovalAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        var validation = ValidateDecision(
            modelId,
            expectedRowVersion,
            comment,
            commandId);

        if (validation is not null)
            return validation;

        var actor = await _currentActor.GetAsync(cancellationToken);
        await _access.DemandAdminAsync(actor.DatabaseCode, cancellationToken);

        var result = await _workflowService.SubmitAsync(
            new ModelApprovalSubmissionCommand
            {
                CommandId = commandId,
                DatabaseCode = actor.DatabaseCode,
                ModelVersionId = modelId,
                ExpectedModelRowVersion = expectedRowVersion,
                Comment = comment.Trim()
            },
            cancellationToken);

        return ToFeedback(result);
    }

    public Task<CommandFeedback> ApproveAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            modelId,
            expectedRowVersion,
            comment,
            commandId,
            "Approve",
            cancellationToken);

    public Task<CommandFeedback> RejectAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            modelId,
            expectedRowVersion,
            comment,
            commandId,
            "Reject",
            cancellationToken);

    public Task<CommandFeedback> ReturnAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        CancellationToken cancellationToken = default) =>
        DecideAsync(
            modelId,
            expectedRowVersion,
            comment,
            commandId,
            "Return",
            cancellationToken);

    private async Task<CommandFeedback> DecideAsync(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId,
        string decision,
        CancellationToken cancellationToken)
    {
        var validation = ValidateDecision(
            modelId,
            expectedRowVersion,
            comment,
            commandId);

        if (validation is not null)
            return validation;

        var actor = await _currentActor.GetAsync(cancellationToken);
        await _access.DemandOperateAsync(
            actor.DatabaseCode,
            projectCode: null,
            cancellationToken);

        var command = new ModelApprovalDecisionCommand
        {
            CommandId = commandId,
            DatabaseCode = actor.DatabaseCode,
            ModelVersionId = modelId,
            ExpectedModelRowVersion = expectedRowVersion,
            Decision = decision,
            Comment = comment.Trim()
        };

        var result = decision switch
        {
            "Approve" => await _workflowService.ApproveAsync(command, cancellationToken),
            "Reject" => await _workflowService.RejectAsync(command, cancellationToken),
            "Return" => await _workflowService.ReturnAsync(command, cancellationToken),
            _ => throw new InvalidOperationException("Unsupported model decision.")
        };

        _logger.LogInformation(
            "Model governance workflow decision completed. DatabaseCode: {DatabaseCode}, ModelVersionId: {ModelVersionId}, Decision: {Decision}, CommandId: {CommandId}, ActorUserId: {ActorUserId}, ResultCode: {ResultCode}",
            actor.DatabaseCode,
            modelId,
            decision,
            commandId,
            actor.UserId,
            result.ResultCode);

        return ToFeedback(result);
    }

    private static ModelVersionCreationFeedback? ValidateCreation(
        CreateModelVersionWorkspaceRequest request)
    {
        if (request.CommandId == Guid.Empty)
            return FailureCreation("InvalidCommand", "A command ID is required.");
        if (request.BaseModelVersionId == Guid.Empty)
            return FailureCreation("BaseModelRequired", "Select a base model version.");
        if (string.IsNullOrWhiteSpace(request.NewVersion))
            return FailureCreation("VersionRequired", "Enter the new model version.");
        if (string.IsNullOrWhiteSpace(request.FeatureSchemaVersion))
            return FailureCreation("FeatureSchemaRequired", "Enter the feature schema version.");
        if (string.IsNullOrWhiteSpace(request.Algorithm))
            return FailureCreation("AlgorithmRequired", "Enter the model algorithm.");
        if (request.Weights.Count == 0)
            return FailureCreation("WeightsRequired", "At least one feature weight is required.");
        if (request.Weights.Any(row => string.IsNullOrWhiteSpace(row.FeatureCode)))
            return FailureCreation("FeatureCodeRequired", "Every weight must have a feature code.");
        if (request.Weights.GroupBy(row => row.FeatureCode.Trim(), StringComparer.OrdinalIgnoreCase).Any(group => group.Count() > 1))
            return FailureCreation("DuplicateFeature", "Feature codes must be unique.");
        if (request.Weights.Any(row => row.NewWeight < 0m || row.NewWeight > 1m))
            return FailureCreation("InvalidWeight", "Each feature weight must be between 0 and 1.");

        var total = request.Weights.Sum(row => row.NewWeight);
        if (total < 0.999m || total > 1.001m)
            return FailureCreation("InvalidWeightTotal", $"Feature weights must total 1.0000. Current total: {total:0.0000}.");

        if (!(request.ModerateThreshold < request.HighThreshold &&
              request.HighThreshold < request.CriticalThreshold &&
              request.ModerateThreshold >= 0m &&
              request.CriticalThreshold <= 100m))
        {
            return FailureCreation(
                "InvalidThresholds",
                "Thresholds must satisfy 0 ≤ Moderate < High < Critical ≤ 100.");
        }

        if (request.EffectiveToUtc.HasValue &&
            request.EffectiveToUtc.Value <= request.EffectiveFromUtc)
        {
            return FailureCreation(
                "InvalidEffectivePeriod",
                "Effective To must be later than Effective From.");
        }

        var justification = request.Justification.Trim();
        if (justification.Length < MinimumCommentLength || justification.Length > MaximumCommentLength)
        {
            return FailureCreation(
                "JustificationRequired",
                $"Justification must contain {MinimumCommentLength} to {MaximumCommentLength} characters.");
        }

        return null;
    }

    private static CommandFeedback? ValidateDecision(
        Guid modelId,
        long expectedRowVersion,
        string comment,
        Guid commandId)
    {
        if (modelId == Guid.Empty)
            return CommandFeedback.Failure("InvalidCommand", "A model version ID is required.");
        if (commandId == Guid.Empty)
            return CommandFeedback.Failure("InvalidCommand", "A command ID is required.");
        if (expectedRowVersion <= 0)
            return CommandFeedback.Failure("InvalidCommand", "A valid model row version is required.");

        var normalizedComment = comment?.Trim() ?? string.Empty;
        if (normalizedComment.Length < MinimumCommentLength)
        {
            return CommandFeedback.Failure(
                "DecisionCommentRequired",
                $"Enter a decision comment of at least {MinimumCommentLength} characters.");
        }
        if (normalizedComment.Length > MaximumCommentLength)
        {
            return CommandFeedback.Failure(
                "DecisionCommentTooLong",
                $"The decision comment cannot exceed {MaximumCommentLength} characters.");
        }

        return null;
    }

    private static CommandFeedback ToFeedback(ModelApprovalCommandResult result) =>
        result.Succeeded
            ? CommandFeedback.Success(result.ResultCode, result.Message)
            : CommandFeedback.Failure(
                result.ResultCode,
                result.Message,
                result.IsConcurrencyConflict);

    private static ModelVersionCreationFeedback FailureCreation(
        string code,
        string message) =>
        new()
        {
            Succeeded = false,
            Code = code,
            Message = message
        };

    private static ModelGovernanceRow Map(
        ExecutionRiskModelDefinition model,
        IReadOnlyCollection<ModelEvaluationMetric> metrics)
    {
        decimal? Metric(string code) =>
            metrics.FirstOrDefault(metric =>
                string.Equals(metric.MetricCode, code, StringComparison.OrdinalIgnoreCase))?.MetricValue;

        var sampleSize = metrics.Count == 0
            ? (int?)null
            : metrics.Max(metric => metric.SampleSize);

        return new ModelGovernanceRow
        {
            ModelId = model.ModelVersionId,
            ModelCode = model.ModelCode,
            Name = model.ModelCode,
            Version = model.Version,
            Status = model.Status,
            IsActive = string.Equals(model.Status, "Active", StringComparison.OrdinalIgnoreCase),
            CreatedAtUtc = model.CreatedAtUtc,
            ApprovedAtUtc = model.ApprovedAtUtc,
            EffectiveFromUtc = model.EffectiveFromUtc,
            EffectiveToUtc = model.EffectiveToUtc,
            Precision = Metric("HIGH_RISK_PRECISION"),
            Recall = Metric("HIGH_RISK_RECALL"),
            DriftScore = Metric("BRIER_SCORE"),
            MetricStatus = ResolveMetricStatus(metrics),
            MetricSampleSize = sampleSize,
            RowVersion = model.RowVersion
        };
    }

    private static string ResolveMetricStatus(
        IReadOnlyCollection<ModelEvaluationMetric> metrics)
    {
        if (metrics.Count == 0)
            return "Unknown";
        if (metrics.Any(metric => string.Equals(metric.Status, "Critical", StringComparison.OrdinalIgnoreCase)))
            return "Critical";
        if (metrics.Any(metric => string.Equals(metric.Status, "Warning", StringComparison.OrdinalIgnoreCase)))
            return "Warning";
        return "Healthy";
    }

    private static string ToDisplayName(string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        var normalized = value.Replace('_', ' ').Replace('-', ' ');
        normalized = Regex.Replace(normalized, "([a-z0-9])([A-Z])", "$1 $2");
        return string.Join(
            ' ',
            normalized.Split(' ', StringSplitOptions.RemoveEmptyEntries)
                .Select(part => char.ToUpperInvariant(part[0]) + part[1..]));
    }

    private static DateTime EnsureUtc(DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };
}
