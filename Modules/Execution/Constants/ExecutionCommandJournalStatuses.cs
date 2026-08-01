namespace SmartHouse.Modules.Execution.Governance.Constants;

public static class ExecutionCommandJournalStatuses
{
    public const string Processing = "Processing";
    public const string Completed = "Completed";
    public const string Rejected = "Rejected";
    public const string Failed = "Failed";

    public static IReadOnlySet<string> Terminal { get; } =
        new HashSet<string>(
            [Completed, Rejected, Failed],
            StringComparer.OrdinalIgnoreCase);
}
