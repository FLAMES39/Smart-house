namespace SmartHouse.Modules.Execution.Outbox.Constants;

public static class ExecutionOutboxStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Retry = "Retry";
    public const string Published = "Published";
    public const string DeadLetter = "DeadLetter";
    public const string Ignored = "Ignored";

    public static IReadOnlySet<string> Terminal { get; } =
        new HashSet<string>(
            [Published, DeadLetter, Ignored],
            StringComparer.OrdinalIgnoreCase);
}

public static class ExecutionHandlerDeliveryStatuses
{
    public const string Pending = "Pending";
    public const string Processing = "Processing";
    public const string Retry = "Retry";
    public const string Completed = "Completed";
    public const string DeadLetter = "DeadLetter";
}
