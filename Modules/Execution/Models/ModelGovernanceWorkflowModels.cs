using System.Collections.ObjectModel;

namespace SmartHouse.Modules.Execution.Intelligence.Models;

public sealed record ModelVersionDraftRequest
{
    public Guid CommandId { get; init; }
    public Guid BaseModelVersionId { get; init; }
    public string NewVersion { get; init; } = string.Empty;
    public string FeatureSchemaVersion { get; init; } = string.Empty;
    public string Algorithm { get; init; } = string.Empty;
    public IReadOnlyDictionary<string, decimal> Weights { get; init; } =
        new ReadOnlyDictionary<string, decimal>(
            new Dictionary<string, decimal>(StringComparer.OrdinalIgnoreCase));
    public decimal ModerateThreshold { get; init; }
    public decimal HighThreshold { get; init; }
    public decimal CriticalThreshold { get; init; }
    public DateTime EffectiveFromUtc { get; init; }
    public DateTime? EffectiveToUtc { get; init; }
    public string Justification { get; init; } = string.Empty;
}

public sealed record ModelVersionDraftResult(
    bool Succeeded,
    string ResultCode,
    string Message,
    Guid? ModelVersionId = null,
    long? RowVersion = null);

public sealed record ModelApprovalSubmissionCommand
{
    public Guid CommandId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public Guid ModelVersionId { get; init; }
    public long ExpectedModelRowVersion { get; init; }
    public string Comment { get; init; } = string.Empty;
}

public sealed record ModelApprovalDecisionCommand
{
    public Guid CommandId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public Guid ModelVersionId { get; init; }
    public long ExpectedModelRowVersion { get; init; }
    public string Decision { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
}

public sealed record ModelApprovalCommandResult(
    bool Succeeded,
    string ResultCode,
    string Message,
    string? RequestNo = null,
    string? RequestStatus = null,
    string? CurrentRoleCode = null,
    long? ModelRowVersion = null,
    long? RequestRowVersion = null,
    bool IsConcurrencyConflict = false);

public sealed record ModelGovernanceWorkflowPreview
{
    public string WorkflowCode { get; init; } = string.Empty;
    public string WorkflowName { get; init; } = string.Empty;
    public IReadOnlyList<string> RoleCodes { get; init; } = Array.Empty<string>();
    public string FirstRoleCode => RoleCodes.FirstOrDefault() ?? string.Empty;
    public int ApprovalLevels => RoleCodes.Count;
    public bool IsConfigured =>
        !string.IsNullOrWhiteSpace(WorkflowCode) && ApprovalLevels > 0;
}

public sealed record ModelApprovalRuntime
{
    public string RequestNo { get; init; } = string.Empty;
    public string ActiveKey { get; init; } = string.Empty;
    public Guid ModelVersionId { get; init; }
    public string ModelCode { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string RequestStatus { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public int ApprovalLevel { get; init; }
    public long RequestRowVersion { get; init; }
    public long ModelRowVersion { get; init; }
    public string ModelStatus { get; init; } = string.Empty;
}

public sealed record ModelApprovalQueueItem
{
    public string RequestNo { get; init; } = string.Empty;
    public Guid ModelVersionId { get; init; }
    public string ModelCode { get; init; } = string.Empty;
    public string Version { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public int ApprovalLevel { get; init; }
    public string RequestedByUserId { get; init; } = string.Empty;
    public DateTime RequestedAtUtc { get; init; }
    public string SubmissionComment { get; init; } = string.Empty;
    public long RequestRowVersion { get; init; }
    public long ModelRowVersion { get; init; }
}
