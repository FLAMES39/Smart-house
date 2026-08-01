//namespace SmartHouse.Modules.Execution.Ai.Models
//{
//    public class ExecutionEventCopilotModels
//    {
//    }
//}
namespace SmartHouse.Modules.Execution.Ai.Models;

public sealed record ExecutionEventCopilotRequest
{
    public Guid EventId { get; init; }

    public string Question { get; init; } = string.Empty;

    public ExecutionEventCopilotContext Context { get; init; } = new();

    public IReadOnlyList<ExecutionEventCopilotTurn> History { get; init; } =
        Array.Empty<ExecutionEventCopilotTurn>();
}

public sealed record ExecutionEventCopilotContext
{
    public string EventType { get; init; } = string.Empty;

    public string Status { get; init; } = string.Empty;

    public string AggregateType { get; init; } = string.Empty;

    public string AggregateId { get; init; } = string.Empty;

    public Guid CorrelationId { get; init; }

    public DateTime OccurredAtUtc { get; init; }

    public int AttemptCount { get; init; }

    public DateTime? LockedUntilUtc { get; init; }

    public string? CurrentHandler { get; init; }

    public string? LastErrorCode { get; init; }

    public string? LastError { get; init; }

    public string? AssessmentSource { get; init; }

    public string? PrimaryDiagnosis { get; init; }

    public string? AssessmentSummary { get; init; }

    public string? Disposition { get; init; }

    public string? ConfidenceLevel { get; init; }

    public decimal? ConfidenceScore { get; init; }

    public bool IsReadOnly { get; init; }

    public bool CanRequeue { get; init; }

    public bool CanReplayHandler { get; init; }

    public bool CanReleaseLease { get; init; }

    public bool CanIgnore { get; init; }

    public IReadOnlyList<ExecutionEventCopilotEvidence> Evidence { get; init; } =
        Array.Empty<ExecutionEventCopilotEvidence>();

    public IReadOnlyList<string> HandlerEvidence { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> OperationHistory { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> Recommendations { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> InvestigationSteps { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> Uncertainties { get; init; } =
        Array.Empty<string>();
}

public sealed record ExecutionEventCopilotEvidence
{
    public string Label { get; init; } = string.Empty;

    public string Value { get; init; } = string.Empty;
}

public sealed record ExecutionEventCopilotTurn
{
    public Guid MessageId { get; init; } = Guid.NewGuid();

    public string Role { get; init; } = string.Empty;

    public string Content { get; init; } = string.Empty;

    public DateTime CreatedAtUtc { get; init; } = DateTime.UtcNow;

    public bool IsError { get; init; }

    public IReadOnlyList<string> EvidenceReferences { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> SuggestedQuestions { get; init; } =
        Array.Empty<string>();
}

public sealed record ExecutionEventCopilotResponse
{
    public bool Succeeded { get; init; }

    public string Answer { get; init; } = string.Empty;

    public string ConfidenceLabel { get; init; } = "Insufficient";

    public string? ErrorCode { get; init; }

    public IReadOnlyList<string> EvidenceReferences { get; init; } =
        Array.Empty<string>();

    public IReadOnlyList<string> SuggestedQuestions { get; init; } =
        Array.Empty<string>();

    public static ExecutionEventCopilotResponse Success(
        string answer,
        string confidenceLabel,
        IReadOnlyList<string>? evidenceReferences = null,
        IReadOnlyList<string>? suggestedQuestions = null)
    {
        return new ExecutionEventCopilotResponse
        {
            Succeeded = true,
            Answer = answer,
            ConfidenceLabel = confidenceLabel,
            EvidenceReferences =
                evidenceReferences ?? Array.Empty<string>(),
            SuggestedQuestions =
                suggestedQuestions ?? Array.Empty<string>()
        };
    }

    public static ExecutionEventCopilotResponse Failure(
        string errorCode,
        string message)
    {
        return new ExecutionEventCopilotResponse
        {
            Succeeded = false,
            ErrorCode = errorCode,
            Answer = message,
            ConfidenceLabel = "Insufficient"
        };
    }
}