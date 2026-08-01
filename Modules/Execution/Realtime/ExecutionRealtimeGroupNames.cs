using System.Security.Cryptography;
using System.Text;

namespace SmartHouse.Modules.Execution.Integration.Realtime;

public static class ExecutionRealtimeGroupNames
{
    public static string Project(
        string databaseCode,
        string projectCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            projectCode);

        return "execution-project-" +
               Hash(
                   $"{databaseCode.Trim()}|" +
                   $"{projectCode.Trim()}");
    }

    public static string Resource(
        string databaseCode,
        string resourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            resourceId);

        return "execution-resource-" +
               Hash(
                   $"{databaseCode.Trim()}|" +
                   $"{resourceId.Trim()}");
    }

    public static string WorkflowRole(
        string databaseCode,
        string roleCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            roleCode);

        return "execution-workflow-" +
               Hash(
                   $"{databaseCode.Trim()}|" +
                   $"{roleCode.Trim()}");
    }

    private static string Hash(string value)
    {
        var bytes = SHA256.HashData(
            Encoding.UTF8.GetBytes(value));

        return Convert
            .ToHexString(bytes)[..32]
            .ToLowerInvariant();
    }
}
