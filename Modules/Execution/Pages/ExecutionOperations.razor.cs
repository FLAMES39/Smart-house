using Microsoft.AspNetCore.Components;
using Microsoft.AspNetCore.Components.Web;
using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Security;
using Syncfusion.Blazor.Grids;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class ExecutionOperationsBase
    : ComponentBase, IAsyncDisposable
{
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private bool _reloading;

    [Inject]
    protected IStage12OperationsGateway Gateway { get; set; } = default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService { get; set; } =
        default!;

    [Inject]
    protected NavigationManager Navigation { get; set; } = default!;

    [Inject]
    protected ILogger<ExecutionOperationsBase> Logger { get; set; } =
        default!;

    [SupplyParameterFromQuery(Name = "range")]
    public string? RangeQuery { get; set; }

    [SupplyParameterFromQuery(Name = "status")]
    public string? StatusQuery { get; set; }

    [SupplyParameterFromQuery(Name = "eventType")]
    public string? EventTypeQuery { get; set; }

    [SupplyParameterFromQuery(Name = "aggregateId")]
    public string? AggregateIdQuery { get; set; }

    [SupplyParameterFromQuery(Name = "search")]
    public string? SearchQuery { get; set; }

    protected WorkspaceLoadState LoadState { get; set; } =
        WorkspaceLoadState.Initial;

    protected WorkspaceError? Error { get; set; }
    protected OperationHealthSnapshot? Health { get; set; }
    protected ExecutionWorkspaceAccess Access { get; set; } = new();

    protected IReadOnlyList<OperationEventRow> Events { get; set; } =
        Array.Empty<OperationEventRow>();

    protected SfGrid<OperationEventRow>? OutboxGrid { get; set; }

    protected string SelectedTimeRange { get; set; } = "7";
    protected string StatusFilter { get; set; } = string.Empty;
    protected string EventTypeFilter { get; set; } = string.Empty;
    protected string AggregateIdFilter { get; set; } = string.Empty;
    protected string SearchText { get; set; } = string.Empty;
    protected long TotalEventCount { get; set; }

    protected bool IsRefreshing => _reloading && Health is not null;
    protected bool IsWorkspaceBusy => _reloading;

    protected int ActiveFilterCount =>
        (SelectedTimeRange == "7" ? 0 : 1) +
        (string.IsNullOrWhiteSpace(StatusFilter) ? 0 : 1) +
        (string.IsNullOrWhiteSpace(EventTypeFilter) ? 0 : 1) +
        (string.IsNullOrWhiteSpace(AggregateIdFilter) ? 0 : 1) +
        (string.IsNullOrWhiteSpace(SearchText) ? 0 : 1);

    protected IReadOnlyList<FilterOption> TimeRangeOptions { get; } =
    [
        new("1", "Last 24 hours"),
        new("3", "Last 3 days"),
        new("7", "Last 7 days"),
        new("14", "Last 14 days"),
        new("30", "Last 30 days")
    ];

    protected IReadOnlyList<FilterOption> StatusOptions { get; } =
    [
        new(string.Empty, "All statuses"),
        new("Pending", "Pending"),
        new("Processing", "Processing"),
        new("Retry", "Retry"),
        new("Published", "Published"),
        new("DeadLetter", "Dead letter"),
        new("Ignored", "Ignored")
    ];

    protected IReadOnlyList<OperationEventRow> VisibleEvents =>
        Events
            .Where(MatchesLocalFilters)
            .OrderByDescending(row => row.OccurredAtUtc)
            .ToArray();

    protected IReadOnlyList<EventTrendPoint> EventsOverTime =>
        BuildEventsOverTime();

    protected IReadOnlyList<ErrorCodeSummary> TopErrorCodes =>
        VisibleEvents
            .Where(row => !string.IsNullOrWhiteSpace(row.LastErrorCode))
            .GroupBy(
                row => row.LastErrorCode!.Trim(),
                StringComparer.OrdinalIgnoreCase)
            .Select(group => new ErrorCodeSummary(group.Key, group.Count()))
            .OrderByDescending(item => item.Count)
            .ThenBy(item => item.Code, StringComparer.OrdinalIgnoreCase)
            .Take(5)
            .ToArray();

    protected int PendingVisibleCount => CountVisibleStatus("Pending");
    protected int RetryVisibleCount => CountVisibleStatus("Retry");
    protected int PublishedVisibleCount =>
        CountVisibleStatus("Published") + CountVisibleStatus("Processed");
    protected int DeadLetterVisibleCount => CountVisibleStatus("DeadLetter");

    protected decimal SlaCompliancePercent
    {
        get
        {
            if (Health is null)
                return 0m;

            var monitored = Math.Max(
                1,
                VisibleEvents.Count + Health.ActiveSlaBreaches);

            return Math.Clamp(
                100m - Health.ActiveSlaBreaches * 100m / monitored,
                0m,
                100m);
        }
    }
    protected void OnEventRecordClick(RecordClickEventArgs<OperationEventRow> args)
    {
        if (_disposed)
            return;

        var selected = args.RowData;

        if (selected is null)
        {
            Logger.LogWarning(
                "Execution event row click did not contain row data.");

            return;
        }

        if (selected.EventId == Guid.Empty)
        {
            Logger.LogWarning(
                "Execution event row contains an empty event ID. " +
                "EventType: {EventType}, AggregateType: {AggregateType}, " +
                "AggregateId: {AggregateId}",
                selected.EventType,
                selected.AggregateType,
                selected.AggregateId);

            return;
        }

        var returnUrl =
            Uri.EscapeDataString(BuildReturnUrl());

        var targetUrl =
            $"/execution/operations/events/{selected.EventId:D}" +
            $"?returnUrl={returnUrl}";

        Logger.LogInformation(
            "Opening execution event workspace. " +
            "EventId: {EventId}, TargetUrl: {TargetUrl}",
            selected.EventId,
            targetUrl);

        Navigation.NavigateTo(targetUrl);
    }
    protected string OverallStatusCss =>
        (Health?.OverallStatus ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "critical" => "ops-state-critical",
            "degraded" => "ops-state-warning",
            "warning" => "ops-state-warning",
            _ => "ops-state-healthy"
        };

    protected string OverallStatusSummary =>
        OverallStatusCss switch
        {
            "ops-state-critical" => "Immediate operational attention",
            "ops-state-warning" => "Degraded service conditions",
            _ => "All monitored services are stable"
        };

    protected string CapturedAtText =>
        Health?.CapturedAtUtc == default
            ? "Not available"
            : Health!.CapturedAtUtc.ToLocalTime()
                .ToString("dd/MM/yyyy HH:mm:ss");

    protected string SelectedTimeRangeText =>
        TimeRangeOptions
            .FirstOrDefault(option => option.Value == SelectedTimeRange)
            ?.Text ?? "Last 7 days";

    protected override Task OnInitializedAsync()
    {
        HydrateFiltersFromQuery();
        return ReloadAsync();
    }

    protected async Task ReloadAsync()
    {
        if (_disposed || _reloading)
            return;

        var hadLoadedWorkspace = Health is not null;
        _reloading = true;
        Error = null;

        if (!hadLoadedWorkspace)
            LoadState = WorkspaceLoadState.Loading;
        else
            await InvokeAsync(StateHasChanged);

        try
        {
            var token = _lifetime.Token;
            Access = await AccessService.GetAsync(token);

            if (!Access.CanReadWorkspace)
            {
                ResetWorkspace();
                LoadState = WorkspaceLoadState.Unauthorized;
                return;
            }

            var healthTask = Gateway.GetHealthAsync(token);
            var eventsTask = Gateway.SearchEventsAsync(BuildSearch(), token);

            await Task.WhenAll(healthTask, eventsTask);

            Health = await healthTask;
            var page = await eventsTask;
            Events = page.Items;
            TotalEventCount = page.TotalCount;
            LoadState = WorkspaceLoadState.Ready;
        }
        catch (UnauthorizedAccessException ex)
        {
            ResetWorkspace();
            Error = new WorkspaceError(
                "Execution operations access denied",
                ex.Message,
                "AccessDenied");
            LoadState = WorkspaceLoadState.Unauthorized;

            Logger.LogWarning(
                ex,
                "Execution operations access was denied.");
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the pending load.
        }
        catch (Exception ex)
        {
            if (!hadLoadedWorkspace)
            {
                ResetWorkspace();
                LoadState = WorkspaceLoadState.Error;
            }
            else
            {
                LoadState = WorkspaceLoadState.Ready;
            }

            Error = new WorkspaceError(
                "Execution operations failed",
                "Execution operations could not be refreshed. " +
                "Review the server logs for the complete failure details.",
                "UnexpectedFailure");

            Logger.LogError(
                ex,
                "Failed to load the execution operations overview.");
        }
        finally
        {
            _reloading = false;

            if (!_disposed)
                await InvokeAsync(StateHasChanged);
        }
    }

    protected Task ApplyFiltersAsync() => ReloadAsync();

    protected Task ClearFiltersAsync()
    {
        SelectedTimeRange = "7";
        StatusFilter = string.Empty;
        EventTypeFilter = string.Empty;
        AggregateIdFilter = string.Empty;
        SearchText = string.Empty;
        return ReloadAsync();
    }

    protected Task OnEventSelectedAsync(
        RowSelectEventArgs<OperationEventRow> args)
    {
        var selected = args.Data;
        if (selected is null)
            return Task.CompletedTask;

        var returnUrl = Uri.EscapeDataString(BuildReturnUrl());
        Navigation.NavigateTo(
            $"/execution/operations/events/{selected.EventId:D}" +
            $"?returnUrl={returnUrl}");

        return Task.CompletedTask;
    }

    protected async Task OpenOutboxColumnsAsync(MouseEventArgs args)
    {
        if (OutboxGrid is null)
            return;

        await OutboxGrid.OpenColumnChooserAsync(
            args.ClientX,
            args.ClientY);
    }

    protected string StatusCss(string? status) =>
        (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "published" => "status-published",
            "processed" => "status-published",
            "pending" => "status-pending",
            "processing" => "status-processing",
            "retry" => "status-retry",
            "deadletter" => "status-dead-letter",
            "failed" => "status-dead-letter",
            "ignored" => "status-ignored",
            _ => "status-neutral"
        };

    protected string StatusLabel(string? status) =>
        string.Equals(status, "DeadLetter", StringComparison.OrdinalIgnoreCase)
            ? "Dead letter"
            : string.IsNullOrWhiteSpace(status)
                ? "Unknown"
                : status.Trim();

    protected string LeaseText(DateTime? lockedUntilUtc)
    {
        if (!lockedUntilUtc.HasValue)
            return "—";

        var remaining = lockedUntilUtc.Value - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
            return "Expired";

        if (remaining.TotalHours >= 1)
            return $"{(int)remaining.TotalHours}h {remaining.Minutes}m";

        return $"{Math.Max(0, remaining.Minutes)}m " +
               $"{Math.Max(0, remaining.Seconds)}s";
    }

    protected string LeaseCss(DateTime? lockedUntilUtc)
    {
        if (!lockedUntilUtc.HasValue)
            return "lease-neutral";

        var remaining = lockedUntilUtc.Value - DateTime.UtcNow;
        if (remaining <= TimeSpan.Zero)
            return "lease-expired";

        return remaining <= TimeSpan.FromMinutes(5)
            ? "lease-warning"
            : "lease-healthy";
    }

    protected string EventDotCss(OperationEventRow row) =>
        StatusCss(row.Status) switch
        {
            "status-published" => "event-dot-success",
            "status-retry" => "event-dot-warning",
            "status-dead-letter" => "event-dot-danger",
            "status-processing" => "event-dot-violet",
            "status-pending" => "event-dot-blue",
            _ => "event-dot-neutral"
        };

    protected string MetricWidth(long value)
    {
        if (Health is null)
            return "0%";

        var maximum = new long[]
        {
            Math.Max(1, Health.PendingOutbox),
            Math.Max(1, Health.RetryOutbox),
            Math.Max(1, Health.DeadLetterOutbox),
            Math.Max(1, Health.WorkflowIntegrityFindings),
            Math.Max(1, Health.FailedNotificationDeliveries),
            Math.Max(
                1,
                Health.ExpiredEventLeases + Health.ExpiredHandlerLeases)
        }.Max();

        var percent = Math.Clamp(value * 100m / maximum, 4m, 100m);
        return $"{percent:0.#}%";
    }

    private void HydrateFiltersFromQuery()
    {
        if (!string.IsNullOrWhiteSpace(RangeQuery) &&
            TimeRangeOptions.Any(option => option.Value == RangeQuery))
        {
            SelectedTimeRange = RangeQuery;
        }

        StatusFilter = StatusQuery?.Trim() ?? string.Empty;
        EventTypeFilter = EventTypeQuery?.Trim() ?? string.Empty;
        AggregateIdFilter = AggregateIdQuery?.Trim() ?? string.Empty;
        SearchText = SearchQuery?.Trim() ?? string.Empty;
    }

    private string BuildReturnUrl()
    {
        var query = new List<string>();

        AddQuery(query, "range", SelectedTimeRange);
        AddQuery(query, "status", StatusFilter);
        AddQuery(query, "eventType", EventTypeFilter);
        AddQuery(query, "aggregateId", AggregateIdFilter);
        AddQuery(query, "search", SearchText);

        return query.Count == 0
            ? "/execution/operations"
            : "/execution/operations?" + string.Join("&", query);
    }

    private static void AddQuery(
        ICollection<string> query,
        string name,
        string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return;

        query.Add(
            $"{Uri.EscapeDataString(name)}=" +
            Uri.EscapeDataString(value.Trim()));
    }

    private OperationEventSearch BuildSearch() =>
        new()
        {
            Status = EmptyToNull(StatusFilter),
            EventType = EmptyToNull(EventTypeFilter),
            AggregateId = EmptyToNull(AggregateIdFilter),
            PageNumber = 1,
            PageSize = 200
        };

    private bool MatchesLocalFilters(OperationEventRow row)
    {
        var days = GetSelectedDays();

        if (row.OccurredAtUtc < DateTime.UtcNow.AddDays(-days))
            return false;

        if (string.IsNullOrWhiteSpace(SearchText))
            return true;

        var search = SearchText.Trim();

        return row.EventType.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.AggregateType.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.AggregateId.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.EventId.ToString("D").Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               (row.LastErrorCode?.Contains(
                    search,
                    StringComparison.OrdinalIgnoreCase) ?? false);
    }

    private IReadOnlyList<EventTrendPoint> BuildEventsOverTime()
    {
        var days = GetSelectedDays();
        var start = DateTime.UtcNow.Date.AddDays(-(days - 1));
        var result = new List<EventTrendPoint>(days);

        for (var offset = 0; offset < days; offset++)
        {
            var date = start.AddDays(offset);
            var eventsForDate = Events
                .Where(row => row.OccurredAtUtc.Date == date.Date)
                .ToArray();

            result.Add(new EventTrendPoint
            {
                Label = date.ToLocalTime().ToString("dd MMM"),
                Pending = eventsForDate.Count(row =>
                    StatusEquals(row, "Pending")),
                Retry = eventsForDate.Count(row =>
                    StatusEquals(row, "Retry")),
                Published = eventsForDate.Count(row =>
                    StatusEquals(row, "Published") ||
                    StatusEquals(row, "Processed")),
                DeadLetter = eventsForDate.Count(row =>
                    StatusEquals(row, "DeadLetter"))
            });
        }

        return result;
    }

    private int GetSelectedDays() =>
        int.TryParse(SelectedTimeRange, out var parsed)
            ? Math.Clamp(parsed, 1, 30)
            : 7;

    private int CountVisibleStatus(string status) =>
        VisibleEvents.Count(row => StatusEquals(row, status));

    private static bool StatusEquals(
        OperationEventRow row,
        string status) =>
        string.Equals(
            row.Status,
            status,
            StringComparison.OrdinalIgnoreCase);

    private void ResetWorkspace()
    {
        Health = null;
        Events = Array.Empty<OperationEventRow>();
        TotalEventCount = 0;
    }

    private static string? EmptyToNull(string? value) =>
        string.IsNullOrWhiteSpace(value)
            ? null
            : value.Trim();

    public ValueTask DisposeAsync()
    {
        if (_disposed)
            return ValueTask.CompletedTask;

        _disposed = true;
        _lifetime.Cancel();
        _lifetime.Dispose();

        return ValueTask.CompletedTask;
    }

    protected sealed record FilterOption(string Value, string Text);

    protected sealed class EventTrendPoint
    {
        public string Label { get; init; } = string.Empty;
        public int Pending { get; init; }
        public int Retry { get; init; }
        public int Published { get; init; }
        public int DeadLetter { get; init; }
    }

    protected sealed record ErrorCodeSummary(string Code, int Count);
}
