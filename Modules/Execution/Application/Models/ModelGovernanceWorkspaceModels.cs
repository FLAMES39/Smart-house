namespace SmartHouse.Modules.Execution.Application.Models;

public sealed record ModelWeightEditorRow
{
    public string FeatureCode { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public decimal BaseWeight { get; init; }
    public decimal NewWeight { get; init; }
    public decimal Change => NewWeight - BaseWeight;
    public decimal Percentage => NewWeight * 100m;
}

public sealed record CreateModelVersionWorkspaceRequest
{
    public Guid CommandId { get; init; }
    public Guid BaseModelVersionId { get; init; }
    public string NewVersion { get; init; } = string.Empty;
    public string FeatureSchemaVersion { get; init; } = string.Empty;
    public string Algorithm { get; init; } = string.Empty;
    public IReadOnlyList<ModelWeightEditorRow> Weights { get; init; } =
        Array.Empty<ModelWeightEditorRow>();
    public decimal ModerateThreshold { get; init; }
    public decimal HighThreshold { get; init; }
    public decimal CriticalThreshold { get; init; }
    public DateTime EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtc { get; init; }
    public string Justification { get; init; } = string.Empty;
    public bool SubmitForApproval { get; init; }
}

public sealed record ModelVersionCreationFeedback
{
    public bool Succeeded { get; init; }
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public Guid? ModelVersionId { get; init; }
    public string? RequestNo { get; init; }
    public bool IsConcurrencyConflict { get; init; }
}

public sealed record ModelVersionEditorData
{
    public Guid BaseModelVersionId { get; init; }
    public string ModelCode { get; init; } = string.Empty;
    public string BaseVersion { get; init; } = string.Empty;
    public string BaseStatus { get; init; } = string.Empty;
    public string FeatureSchemaVersion { get; init; } = string.Empty;
    public string Algorithm { get; init; } = string.Empty;
    public IReadOnlyList<ModelWeightEditorRow> Weights { get; init; } =
        Array.Empty<ModelWeightEditorRow>();
    public decimal ModerateThreshold { get; init; }
    public decimal HighThreshold { get; init; }
    public decimal CriticalThreshold { get; init; }
    public DateTime EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtc { get; init; }
    public long BaseRowVersion { get; init; }
}
