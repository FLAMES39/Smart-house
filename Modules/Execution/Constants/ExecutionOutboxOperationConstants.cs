namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;

public static class ExecutionOutboxOperationTypes
{
    public const string RequeueDeadLetter = "RequeueDeadLetter";
    public const string ReplayHandler = "ReplayHandler";
    public const string IgnoreEvent = "IgnoreEvent";
    public const string ReleaseExpiredLease = "ReleaseExpiredLease";
}

public static class ExecutionOutboxOperationStatuses
{
    public const string Started = "Started";
    public const string Succeeded = "Succeeded";
    public const string Rejected = "Rejected";
    public const string Failed = "Failed";
}

public static class ExecutionOutboxOperationsPermissions
{
    public const string View = "Execution.Outbox.View";
    public const string Operate = "Execution.Outbox.Operate";
    public const string Replay = "Execution.Outbox.Replay";
    public const string Ignore = "Execution.Outbox.Ignore";
}

public static class ExecutionOutboxOperationResultCodes
{
    public const string Succeeded = "Succeeded";
    public const string AlreadyCompleted = "AlreadyCompleted";
    public const string InvalidCommand = "InvalidCommand";
    public const string AccessDenied = "AccessDenied";
    public const string EventNotFound = "EventNotFound";
    public const string HandlerNotFound = "HandlerNotFound";
    public const string InvalidState = "InvalidState";
    public const string ActiveLease = "ActiveLease";
    public const string ConcurrencyConflict = "ConcurrencyConflict";
    public const string UnexpectedFailure = "UnexpectedFailure";
}
