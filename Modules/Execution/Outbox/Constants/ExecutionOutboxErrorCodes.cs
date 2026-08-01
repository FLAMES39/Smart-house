namespace SmartHouse.Modules.Execution.Outbox.Constants;

public static class ExecutionOutboxErrorCodes
{
    public const string InvalidEnvelope = "OUTBOX.INVALID_ENVELOPE";
    public const string InvalidPayloadJson = "OUTBOX.INVALID_PAYLOAD_JSON";
    public const string UnsupportedSchemaVersion = "OUTBOX.UNSUPPORTED_SCHEMA_VERSION";
    public const string NoHandler = "OUTBOX.NO_HANDLER";
    public const string DuplicateHandlerName = "OUTBOX.DUPLICATE_HANDLER_NAME";
    public const string HandlerBusy = "OUTBOX.HANDLER_BUSY";
    public const string HandlerFailed = "OUTBOX.HANDLER_FAILED";
    public const string EventLeaseLost = "OUTBOX.EVENT_LEASE_LOST";
    public const string DispatcherLeaseLost = "OUTBOX.DISPATCHER_LEASE_LOST";
    public const string WorkerShutdown = "OUTBOX.WORKER_SHUTDOWN";
    public const string MaximumAttemptsExceeded = "OUTBOX.MAXIMUM_ATTEMPTS_EXCEEDED";
    public const string ExpiredLeaseRecovered = "OUTBOX.EXPIRED_LEASE_RECOVERED";
    public const string UnexpectedFailure = "OUTBOX.UNEXPECTED_FAILURE";
    public const string HandlerLeaseLost ="OUTBOX.HANDLER_LEASE_LOST";
}

