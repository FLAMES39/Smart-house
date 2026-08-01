using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Security.Database.Options;

namespace SmartHouse.Modules.Execution.Outbox.Services;

public sealed class ConfiguredDatabaseCatalog
    : IConfiguredDatabaseCatalog
{
    private readonly DatabaseConnectionOptions _options;
    private readonly IReadOnlyList<string> _databaseCodes;

    public ConfiguredDatabaseCatalog(
        IOptions<DatabaseConnectionOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value
            ?? throw new InvalidOperationException(
                "Database connection options are unavailable.");

        _databaseCodes = _options.Connections.Keys
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(code => code, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public IReadOnlyList<string> GetConfiguredDatabaseCodes() =>
        _databaseCodes;

    public string RequireConfiguredDatabaseCode(
        string databaseCode)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        var normalized = databaseCode.Trim();

        if (!_options.Connections.ContainsKey(normalized))
        {
            throw new InvalidOperationException(
                $"Database connection '{normalized}' is not configured.");
        }

        return normalized;
    }
}
