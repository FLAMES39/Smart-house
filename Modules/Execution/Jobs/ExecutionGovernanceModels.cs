namespace SmartHouse.Modules.Execution.Governance.Platform.Models;

public sealed record GovernanceActor(string UserId, string? DisplayName = null, string? IpAddress = null, string? UserAgent = null);

public sealed record WorkflowIntegrityScanRequest
{
    public Guid ScanId { get; init; } = Guid.NewGuid();
    public string DatabaseCode { get; init; } = string.Empty;
    public string? ProjectCode { get; init; }
    public bool IncludeCompletion { get; init; } = true;
    public bool IncludeReopen { get; init; } = true;
    public GovernanceActor Actor { get; init; } = new(string.Empty);
}

public sealed record WorkflowIntegrityIssue
{
    public Guid IssueId { get; init; }
    public Guid ScanId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string IssueType { get; init; } = string.Empty;
    public string Severity { get; init; } = "Warning";
    public string Module { get; init; } = string.Empty;
    public string SubModule { get; init; } = string.Empty;
    public string RequestNo { get; init; } = string.Empty;
    public string? ProjectCode { get; init; }
    public int? TaskId { get; init; }
    public string? ExpectedValue { get; init; }
    public string? ActualValue { get; init; }
    public string Description { get; init; } = string.Empty;
    public string RecommendedAction { get; init; } = string.Empty;
    public bool AutoRepairable { get; init; }
    public string Status { get; init; } = "Open";
    public DateTime DetectedAtUtc { get; init; }
}

public sealed record WorkflowIntegrityScanResult
{
    public Guid ScanId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public int IssueCount { get; init; }
    public int CriticalCount { get; init; }
    public int WarningCount { get; init; }
    public DateTime StartedAtUtc { get; init; }
    public DateTime CompletedAtUtc { get; init; }
    public IReadOnlyList<WorkflowIntegrityIssue> Issues { get; init; } = [];
}

public sealed record WorkflowRepairCommand
{
    public Guid OperationId { get; init; } = Guid.NewGuid();
    public Guid IssueId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public string ReasonCode { get; init; } = string.Empty;
    public string Justification { get; init; } = string.Empty;
    public long ExpectedIssueVersion { get; init; }
    public GovernanceActor Actor { get; init; } = new(string.Empty);
}

public sealed record GovernanceOperationResult
{
    public Guid OperationId { get; init; }
    public bool Succeeded { get; init; }
    public string ResultCode { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
}

public sealed record BusinessCalendarDefinition
{
    public string CalendarCode { get; init; } = string.Empty;
    public string CalendarName { get; init; } = string.Empty;
    public string TimeZoneId { get; init; } = "UTC";
    public bool IsDefault { get; init; }
    public bool IsActive { get; init; } = true;
    public IReadOnlyList<BusinessWorkingPeriod> WorkingPeriods { get; init; } = [];
}

public sealed record BusinessWorkingPeriod(DayOfWeek DayOfWeek, TimeOnly StartTime, TimeOnly EndTime);

public sealed record WorkflowSlaPolicy
{
    public string PolicyCode { get; init; } = string.Empty;
    public string PolicyName { get; init; } = string.Empty;
    public string FlowTypeCode { get; init; } = string.Empty;
    public string? WorkflowCode { get; init; }
    public string? RoleCode { get; init; }
    public string CalendarCode { get; init; } = string.Empty;
    public int WarningMinutes { get; init; }
    public int BreachMinutes { get; init; }
    public int EscalationMinutes { get; init; }
    public int Priority { get; init; } = 100;
    public bool IsActive { get; init; } = true;
}

public sealed record WorkflowSlaInstance
{
    public Guid InstanceId { get; init; }
    public string RequestNo { get; init; } = string.Empty;
    public string Module { get; init; } = string.Empty;
    public string SubModule { get; init; } = string.Empty;
    public string WorkflowCode { get; init; } = string.Empty;
    public string RoleCode { get; init; } = string.Empty;
    public DateTime StartedAtUtc { get; init; }
    public DateTime WarningAtUtc { get; init; }
    public DateTime BreachAtUtc { get; init; }
    public DateTime EscalationAtUtc { get; init; }
    public string Status { get; init; } = "Active";
}

public sealed record WorkflowDelegation
{
    public Guid DelegationId { get; init; }
    public string RoleCode { get; init; } = string.Empty;
    public string DelegatorUserId { get; init; } = string.Empty;
    public string DelegateUserId { get; init; } = string.Empty;
    public DateTime StartsAtUtc { get; init; }
    public DateTime EndsAtUtc { get; init; }
    public string Reason { get; init; } = string.Empty;
    public string Status { get; init; } = "Active";
}

public sealed record ExecutionHealthSnapshot
{
    public Guid SnapshotId { get; init; }
    public string DatabaseCode { get; init; } = string.Empty;
    public DateTime CapturedAtUtc { get; init; }
    public string OverallStatus { get; init; } = "Healthy";
    public long PendingCommands { get; init; }
    public long CommandsOlderThanTenMinutes { get; init; }
    public long OutboxPending { get; init; }
    public long OutboxRetry { get; init; }
    public long OutboxDeadLetter { get; init; }
    public long ExpiredEventLeases { get; init; }
    public long ExpiredHandlerLeases { get; init; }
    public long OpenIntegrityIssues { get; init; }
    public long ActiveSlaInstances { get; init; }
    public long BreachedSlaInstances { get; init; }
    public long FailedNotificationDeliveries { get; init; }
    public DateTime? OldestPendingOutboxUtc { get; init; }
}

public sealed record GovernanceDashboard
{
    public ExecutionHealthSnapshot Health { get; init; } = new();
    public IReadOnlyList<WorkflowIntegrityIssue> TopIssues { get; init; } = [];
    public IReadOnlyList<WorkflowSlaInstance> BreachedSlas { get; init; } = [];
}
