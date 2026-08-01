using SmartHouse.Modules.Execution.Governance.OutboxOperations.Constants;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Interfaces;
using SmartHouse.Modules.Execution.Governance.OutboxOperations.Models;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Governance.OutboxOperations.Services;

public sealed class ExecutionOutboxOperationsQueryService
    : IExecutionOutboxOperationsQueryService
{
    private readonly IConfiguredDatabaseCatalog _databaseCatalog;
    private readonly IExecutionOutboxOperationsRepository _repository;
    private readonly IExecutionOutboxOperationsAccessEvaluator _access;

    public ExecutionOutboxOperationsQueryService(
        IConfiguredDatabaseCatalog databaseCatalog,
        IExecutionOutboxOperationsRepository repository,
        IExecutionOutboxOperationsAccessEvaluator access)
    {
        _databaseCatalog = databaseCatalog
            ?? throw new ArgumentNullException(nameof(databaseCatalog));
        _repository = repository
            ?? throw new ArgumentNullException(nameof(repository));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
    }

    public async Task<ExecutionOutboxOperationsOverview> GetOverviewAsync(
        string databaseCode,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default)
    {
        var normalized = await AuthorizeAsync(databaseCode, actor, cancellationToken);
        return await _repository.GetOverviewAsync(normalized, cancellationToken);
    }

    public async Task<ExecutionOutboxOperationsPage> SearchAsync(
        string databaseCode,
        ExecutionOutboxOperationsFilter filter,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(filter);
        ValidateFilter(filter);

        var normalized = await AuthorizeAsync(databaseCode, actor, cancellationToken);
        return await _repository.SearchAsync(normalized, filter, cancellationToken);
    }

    public async Task<ExecutionOutboxEventDetails?> GetEventAsync(
        string databaseCode,
        Guid eventId,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty)
            throw new ArgumentException("Event ID is required.", nameof(eventId));

        var normalized = await AuthorizeAsync(databaseCode, actor, cancellationToken);
        return await _repository.GetEventAsync(normalized, eventId, cancellationToken);
    }

    private async Task<string> AuthorizeAsync(
        string databaseCode,
        ExecutionOutboxOperationsActor actor,
        CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(actor);
        var normalized = _databaseCatalog.RequireConfiguredDatabaseCode(databaseCode);

        if (!await _access.HasPermissionAsync(
                normalized,
                actor,
                ExecutionOutboxOperationsPermissions.View,
                cancellationToken))
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view execution outbox operations.");
        }

        return normalized;
    }

    private static void ValidateFilter(ExecutionOutboxOperationsFilter filter)
    {
        if (filter.PageNumber < 1)
            throw new ArgumentOutOfRangeException(nameof(filter), "Page number must be at least 1.");
        if (filter.PageSize is < 1 or > 200)
            throw new ArgumentOutOfRangeException(nameof(filter), "Page size must be between 1 and 200.");
        if (filter.OccurredFromUtc.HasValue && filter.OccurredToUtc.HasValue &&
            filter.OccurredFromUtc > filter.OccurredToUtc)
        {
            throw new ArgumentException("The start date cannot be after the end date.", nameof(filter));
        }
    }
}
