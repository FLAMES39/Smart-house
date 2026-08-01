using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Intelligence.Jobs;
using SmartHouse.Modules.Security.Database.Options;

namespace SmartHouse.Modules.Execution.Intelligence.Adapters;

public sealed class ExecutionIntelligenceTenantCatalog : IExecutionIntelligenceTenantCatalog
{
    private readonly DatabaseConnectionOptions _options;
    public ExecutionIntelligenceTenantCatalog(IOptions<DatabaseConnectionOptions> options) =>
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));

    public Task<IReadOnlyList<string>> GetDatabaseCodesAsync(CancellationToken cancellationToken = default)
    {
        cancellationToken.ThrowIfCancellationRequested();
        var result = _options.Connections
            .Where(x => !string.IsNullOrWhiteSpace(x.Key) && !string.IsNullOrWhiteSpace(x.Value))
            .Select(x => x.Key.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x, StringComparer.OrdinalIgnoreCase)
            .ToArray();
        if (result.Length == 0)
            throw new InvalidOperationException("No tenant database connections are configured.");
        return Task.FromResult<IReadOnlyList<string>>(result);
    }
}
