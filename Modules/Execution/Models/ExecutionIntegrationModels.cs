using System.Text.Json;

namespace SmartHouse.Modules.Execution.Integration.Models;

public sealed record ExecutionEventData
{
    public Guid EventId { get; init; }
    public Guid? CommandId { get; init; }
    public Guid CorrelationId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string EventType { get; init; } = string.Empty;
    public DateTime OccurredAtUtc { get; init; }
    public string ProjectCode { get; init; } = string.Empty;
    public int? TaskId { get; init; }
    public string TaskName { get; init; } = string.Empty;
    public string ProjectName { get; init; } = string.Empty;
    public string RequestNo { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string CurrentRoleCode { get; init; } = string.Empty;
    public string NextRoleCode { get; init; } = string.Empty;
    public string ActorUserId { get; init; } = string.Empty;
    public string ActorName { get; init; } = string.Empty;
    public string RequestedByUserId { get; init; } = string.Empty;
    public string SubmittedByUserId { get; init; } = string.Empty;
    public string PreviousState { get; init; } = string.Empty;
    public string CurrentState { get; init; } = string.Empty;
    public decimal? PreviousProgress { get; init; }
    public decimal? CurrentProgress { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Comment { get; init; } = string.Empty;
    public JsonElement Payload { get; init; }
}

public sealed record ExecutionIdentityContext
{
    public string UserId { get; init; } = string.Empty;
    public string DisplayName { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = "*";
    public string AppCode { get; init; } = string.Empty;
}

public sealed record ExecutionNotificationPolicy
{
    public long PolicyId { get; init; }
    public string PolicyCode { get; init; } = string.Empty;
    public string CompanyCode { get; init; } = "*";
    public string EventType { get; init; } = string.Empty;
    public string? CategoryCode { get; init; }
    public string? TargetScopeCode { get; init; }
    public string RecipientStrategyCode { get; init; } = string.Empty;
    public string? RecipientParameter { get; init; }
    public bool CreateNotification { get; init; }
    public int PriorityLevel { get; init; }
    public string? SubjectTemplate { get; init; }
    public string? BodyHtmlTemplate { get; init; }
    public string? BodyPlainTextTemplate { get; init; }
    public bool IsActive { get; init; }
    public long PolicyVersion { get; init; }
    public IReadOnlyList<ExecutionNotificationPolicyChannel> Channels { get; init; }
        = Array.Empty<ExecutionNotificationPolicyChannel>();
}

public sealed record ExecutionNotificationPolicyChannel
{
    public string ChannelCode { get; init; } = string.Empty;
    public string ChannelName { get; init; } = string.Empty;
    public string ProviderCode { get; init; } = string.Empty;
    public bool IsRequired { get; init; }
}

public sealed record ExecutionNotificationRecipient
{
    public string ResourceId { get; init; } = string.Empty;
    public string ResourceName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string PhoneNo { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
}

public sealed record RenderedExecutionNotification
{
    public string Subject { get; init; } = string.Empty;
    public string BodyHtml { get; init; } = string.Empty;
    public string BodyPlainText { get; init; } = string.Empty;
}

public sealed record ExecutionNotificationPolicySnapshot
{
    public long PolicyId { get; init; }
    public string PolicyCode { get; init; } = string.Empty;
    public long PolicyVersion { get; init; }
    public string CompanyCode { get; init; } = "*";
    public string EventType { get; init; } = string.Empty;
    public string CategoryCode { get; init; } = string.Empty;
    public string TargetScopeCode { get; init; } = string.Empty;
    public string RecipientStrategyCode { get; init; } = string.Empty;
    public string? RecipientParameter { get; init; }
    public IReadOnlyList<ExecutionNotificationPolicyChannel> Channels { get; init; }
        = Array.Empty<ExecutionNotificationPolicyChannel>();
    public ExecutionNotificationRecipient Recipient { get; init; } = new();
    public RenderedExecutionNotification Content { get; init; } = new();
}

public sealed record ExecutionNotificationPlanItem
{
    public string NotificationId { get; init; } = string.Empty;
    public ExecutionNotificationPolicySnapshot Snapshot { get; init; } = new();
}

public sealed record ExecutionNotificationPlan
{
    public Guid EventId { get; init; }
    public string CompanyCode { get; init; } = "*";
    public ExecutionEventData Event { get; init; } = new();
    public IReadOnlyList<ExecutionNotificationPlanItem> Items { get; init; }
        = Array.Empty<ExecutionNotificationPlanItem>();
}

public sealed record ExecutionNotificationDispatchRecord
{
    public long DispatchId { get; init; }
    public Guid EventId { get; init; }
    public long PolicyId { get; init; }
    public long PolicyVersion { get; init; }
    public string RecipientResourceId { get; init; } = string.Empty;
    public string NotificationId { get; init; } = string.Empty;
    public string DispatchStatus { get; init; } = string.Empty;
    public string? DeliveryJobId { get; init; }
    public string PolicySnapshotJson { get; init; } = string.Empty;
}

public sealed record ExecutionNotificationMaterializationRequest
{
    public ExecutionEventData Event { get; init; } = new();
    public ExecutionIdentityContext Identity { get; init; } = new();
    public ExecutionNotificationPolicy Policy { get; init; } = new();
    public ExecutionNotificationRecipient Recipient { get; init; } = new();
    public RenderedExecutionNotification Content { get; init; } = new();
    public string NotificationId { get; init; } = string.Empty;
    public string PolicySnapshotJson { get; init; } = string.Empty;
    public string SystemActor { get; init; } = "SYSTEM";
}

public sealed record ExecutionNotificationDeliveryBundle
{
    public string NotificationId { get; init; } = string.Empty;
    public string ResourceId { get; init; } = string.Empty;
    public string ResourceName { get; init; } = string.Empty;
    public string Email { get; init; } = string.Empty;
    public string PhoneNo { get; init; } = string.Empty;
    public string Subject { get; init; } = string.Empty;
    public string BodyHtml { get; init; } = string.Empty;
    public string BodyPlainText { get; init; } = string.Empty;
    public IReadOnlyList<ExecutionNotificationPolicyChannel> Channels { get; init; }
        = Array.Empty<ExecutionNotificationPolicyChannel>();
}

public sealed record ExecutionDeliveryLease
{
    public bool Acquired { get; init; }
    public bool AlreadyTerminal { get; init; }
    public bool Busy { get; init; }
    public Guid LockToken { get; init; }
    public int AttemptCount { get; init; }
}

public sealed record ExecutionRealtimeUpdate
{
    public Guid EventId { get; init; }
    public Guid CorrelationId { get; init; }
    public string EventType { get; init; } = string.Empty;
    public string Topic { get; init; } = string.Empty;
    public string ProjectCode { get; init; } = string.Empty;
    public int? TaskId { get; init; }
    public string RequestNo { get; init; } = string.Empty;
    public string NotificationId { get; init; } = string.Empty;
    public DateTime OccurredAtUtc { get; init; }
}

public sealed record ExecutionIntegrationValidationIssue
{
    public string DatabaseCode { get; init; } = string.Empty;
    public string Code { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}
