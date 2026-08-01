using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Security;
using System.Globalization;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class ExecutionIntelligenceBase
    : ComponentBase, IAsyncDisposable
{
    private const string AllProjectsValue = "__ALL_PROJECTS__";
    private const string AllRiskBandsValue = "__ALL_RISK_BANDS__";
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private bool _reloading;

    [Inject]
    protected IStage12IntelligenceGateway Gateway { get; set; } = default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService { get; set; } =
        default!;

    [Inject]
    protected ILogger<ExecutionIntelligenceBase> Logger { get; set; } =
        default!;

    protected WorkspaceLoadState LoadState { get; set; } =
        WorkspaceLoadState.Initial;

    protected WorkspaceError? Error { get; set; }
    protected CommandFeedback? Feedback { get; set; }

    protected IReadOnlyList<IntelligenceDashboardRow> Rows { get; set; } =
        Array.Empty<IntelligenceDashboardRow>();

    protected ExecutionWorkspaceAccess Access { get; set; } = new();
    protected bool Busy { get; set; }
    protected DateTime LastUpdatedUtc { get; set; }

    protected string SelectedProject { get; set; } = AllProjectsValue;
    protected string SelectedRiskBand { get; set; } = AllRiskBandsValue;
    protected string SelectedHorizon { get; set; } = "30";
    protected string SelectedScenario { get; set; } = "BASE";
    protected string SearchText { get; set; } = string.Empty;

    protected IReadOnlyList<FilterOption> ProjectOptions =>
        new[]
        {
            new FilterOption(AllProjectsValue, "All projects")
        }
        .Concat(
            Rows.Select(row => row.ProjectCode)
                .Where(value => !string.IsNullOrWhiteSpace(value))
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .OrderBy(value => value, StringComparer.OrdinalIgnoreCase)
                .Select(value => new FilterOption(value, value)))
        .ToArray();

    protected IReadOnlyList<FilterOption> RiskBandOptions { get; } =
    [
        new(AllRiskBandsValue, "All risk bands"),
        new("Critical", "Critical"),
        new("High", "High"),
        new("Moderate", "Moderate"),
        new("Low", "Low")
    ];

    protected IReadOnlyList<FilterOption> HorizonOptions { get; } =
    [
        new("14", "Next 14 days"),
        new("30", "Next 30 days"),
        new("60", "Next 60 days"),
        new("90", "Next 90 days")
    ];

    protected IReadOnlyList<FilterOption> ScenarioOptions { get; } =
    [
        new("BASE", "Base case"),
        new("RECOVERY", "Recovery scenario"),
        new("STRESS", "Stress scenario")
    ];

    protected bool CanRunAnalysis =>
        !Busy &&
        Access.CanMutateProject &&
        !string.IsNullOrWhiteSpace(Access.ProjectCode);

    protected IReadOnlyList<IntelligenceDashboardRow> FilteredRows =>
        Rows.Where(MatchesSelectedFilters)
            .OrderByDescending(row => row.RiskScore)
            .ThenByDescending(row => row.ForecastDelayDays)
            .ThenBy(row => row.ProjectCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.TaskId)
            .ToArray();

    protected int TotalProjectCount =>
        FilteredRows.Select(row => row.ProjectCode)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    protected int AtRiskProjectCount =>
        FilteredRows.Where(IsAtRisk)
            .Select(row => row.ProjectCode)
            .Where(value => !string.IsNullOrWhiteSpace(value))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .Count();

    protected int TotalTaskCount => FilteredRows.Count;
    protected int AtRiskTaskCount => FilteredRows.Count(IsAtRisk);
    protected int CriticalTaskCount =>
        FilteredRows.Count(row => IsRiskBand(row.RiskBand, "Critical"));

    protected decimal AverageForecastCompletionProbability =>
        FilteredRows.Count == 0
            ? 0m
            : FilteredRows.Average(row =>
                ClampRatio(row.ForecastCompletionProbability));

    protected decimal AverageConfidence =>
        FilteredRows.Count == 0
            ? 0m
            : FilteredRows.Average(row => ClampRatio(row.Confidence));

    protected int DelayP90 => Percentile90(
        FilteredRows.Select(row => row.ForecastDelayDays));

    protected IReadOnlyList<RiskHeatRow> HeatMapRows => BuildHeatMapRows();
    protected IReadOnlyList<TrajectoryPoint> ForecastTrajectory =>
        BuildForecastTrajectory();
    protected IReadOnlyList<ScatterPoint> RiskScatterPoints =>
        BuildRiskScatterPoints();
    protected IReadOnlyList<MilestoneForecastItem> MilestoneTimeline =>
        BuildMilestoneTimeline();
    protected IReadOnlyList<RecommendationItem> Recommendations =>
        BuildRecommendations();
    protected IReadOnlyList<RiskDriverItem> RiskDrivers => BuildRiskDrivers();

    protected string LastUpdatedText =>
        LastUpdatedUtc == default
            ? "Not available"
            : LastUpdatedUtc.ToLocalTime().ToString("dd MMM yyyy HH:mm");

    protected override Task OnInitializedAsync() => ReloadAsync();

    protected async Task ReloadAsync()
    {
        if (_disposed || _reloading)
            return;

        _reloading = true;
        LoadState = WorkspaceLoadState.Loading;
        Error = null;

        try
        {
            var token = _lifetime.Token;
            Access = await AccessService.GetAsync(token);

            if (!Access.CanReadWorkspace)
            {
                Rows = Array.Empty<IntelligenceDashboardRow>();
                LoadState = WorkspaceLoadState.Unauthorized;
                return;
            }

            Rows = await Gateway.GetDashboardAsync(token);
            LastUpdatedUtc = DateTime.UtcNow;
            NormalizeProjectSelection();

            LoadState = Rows.Count == 0
                ? WorkspaceLoadState.Empty
                : WorkspaceLoadState.Ready;
        }
        catch (UnauthorizedAccessException ex)
        {
            Rows = Array.Empty<IntelligenceDashboardRow>();
            Error = new WorkspaceError(
                "Intelligence access denied",
                ex.Message,
                "AccessDenied");
            LoadState = WorkspaceLoadState.Unauthorized;

            Logger.LogWarning(
                ex,
                "Execution intelligence access was denied.");
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the pending load.
        }
        catch (Exception ex)
        {
            Rows = Array.Empty<IntelligenceDashboardRow>();
            Error = new WorkspaceError(
                "Intelligence workspace failed",
                "Execution intelligence could not be loaded. " +
                "Review the server logs for the complete failure details.",
                "UnexpectedFailure");
            LoadState = WorkspaceLoadState.Error;

            Logger.LogError(
                ex,
                "Failed to load the Stage 12 intelligence workspace.");
        }
        finally
        {
            _reloading = false;
        }
    }

    protected async Task RunAnalysisAsync()
    {
        if (!CanRunAnalysis || _disposed)
            return;

        Busy = true;
        Error = null;
        Feedback = null;

        var commandId = Guid.NewGuid();

        try
        {
            Feedback = await Gateway.RunProjectAnalysisAsync(
                Access.ProjectCode!,
                commandId,
                _lifetime.Token);

            if (Feedback.Succeeded)
                await ReloadAsync();
        }
        catch (UnauthorizedAccessException ex)
        {
            Feedback = CommandFeedback.Failure(
                "AccessDenied",
                ex.Message);

            Logger.LogWarning(
                ex,
                "Execution intelligence analysis was denied. CommandId: {CommandId}, ProjectCode: {ProjectCode}",
                commandId,
                Access.ProjectCode);
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the operation.
        }
        catch (Exception ex)
        {
            Feedback = CommandFeedback.Failure(
                "UnexpectedFailure",
                "The intelligence analysis failed unexpectedly. " +
                "Review the server logs before retrying.");

            Logger.LogError(
                ex,
                "Execution intelligence analysis failed. CommandId: {CommandId}, ProjectCode: {ProjectCode}",
                commandId,
                Access.ProjectCode);
        }
        finally
        {
            Busy = false;
        }
    }

    protected void ClearFilters()
    {
        SelectedProject = AllProjectsValue;
        SelectedRiskBand = AllRiskBandsValue;
        SelectedHorizon = "30";
        SelectedScenario = "BASE";
        SearchText = string.Empty;
    }

    protected string GetRiskCss(string? riskBand) =>
        NormalizeRiskBand(riskBand) switch
        {
            "critical" => "risk-critical",
            "high" => "risk-high",
            "moderate" => "risk-moderate",
            _ => "risk-low"
        };

    protected string FormatPercent(decimal value) =>
        $"{ClampRatio(value):P1}";

    protected string FormatDate(DateTime? value) =>
        value.HasValue
            ? value.Value.ToLocalTime().ToString("dd MMM yyyy")
            : "Not forecast";

    protected string FormatSignedDays(int value) =>
        value > 0 ? $"+{value}" : value.ToString();

    private bool MatchesSelectedFilters(IntelligenceDashboardRow row)
    {
        if (!string.Equals(
                SelectedProject,
                AllProjectsValue,
                StringComparison.OrdinalIgnoreCase) &&
            !string.Equals(
                row.ProjectCode,
                SelectedProject,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (!string.Equals(
                SelectedRiskBand,
                AllRiskBandsValue,
                StringComparison.OrdinalIgnoreCase) &&
            !IsRiskBand(row.RiskBand, SelectedRiskBand))
        {
            return false;
        }

        if (!string.IsNullOrWhiteSpace(SearchText))
        {
            var search = SearchText.Trim();
            var match =
                row.ProjectCode.Contains(
                    search,
                    StringComparison.OrdinalIgnoreCase) ||
                row.TaskName.Contains(
                    search,
                    StringComparison.OrdinalIgnoreCase) ||
                row.TaskId.ToString().Contains(
                    search,
                    StringComparison.OrdinalIgnoreCase) ||
                row.Explanation.Contains(
                    search,
                    StringComparison.OrdinalIgnoreCase);

            if (!match)
                return false;
        }

        return true;
    }

    private void NormalizeProjectSelection()
    {
        if (string.Equals(
                SelectedProject,
                AllProjectsValue,
                StringComparison.OrdinalIgnoreCase))
        {
            return;
        }

        if (Rows.All(row =>
                !string.Equals(
                    row.ProjectCode,
                    SelectedProject,
                    StringComparison.OrdinalIgnoreCase)))
        {
            SelectedProject = AllProjectsValue;
        }
    }

    private IReadOnlyList<RiskHeatRow> BuildHeatMapRows()
    {
        var source = FilteredRows;
        var riskBands = new[] { "Critical", "High", "Moderate", "Low" };
        var delayBands = new[]
        {
            new DelayBand("On time", int.MinValue, 0),
            new DelayBand("1–7 days", 1, 7),
            new DelayBand("8–30 days", 8, 30),
            new DelayBand("31+ days", 31, int.MaxValue)
        };

        var counts = riskBands
            .SelectMany(riskBand => delayBands.Select(delayBand =>
                source.Count(row =>
                    IsRiskBand(row.RiskBand, riskBand) &&
                    row.ForecastDelayDays >= delayBand.Minimum &&
                    row.ForecastDelayDays <= delayBand.Maximum)))
            .ToArray();

        var maximum = Math.Max(1, counts.DefaultIfEmpty(0).Max());

        return riskBands.Select(riskBand =>
            new RiskHeatRow(
                riskBand,
                delayBands.Select(delayBand =>
                {
                    var count = source.Count(row =>
                        IsRiskBand(row.RiskBand, riskBand) &&
                        row.ForecastDelayDays >= delayBand.Minimum &&
                        row.ForecastDelayDays <= delayBand.Maximum);

                    var intensity = (int)Math.Ceiling(count * 4d / maximum);
                    intensity = Math.Clamp(intensity, 0, 4);

                    return new RiskHeatCell(
                        delayBand.Label,
                        count,
                        $"heat-{NormalizeRiskBand(riskBand)}-{intensity}");
                }).ToArray()))
            .ToArray();
    }

    private IReadOnlyList<TrajectoryPoint> BuildForecastTrajectory()
    {
        var source = FilteredRows
            .Where(row => row.ForecastCompletionAtUtc.HasValue)
            .ToArray();

        if (source.Length == 0)
            return Array.Empty<TrajectoryPoint>();

        var horizonDays = int.TryParse(SelectedHorizon, out var parsed)
            ? Math.Clamp(parsed, 14, 90)
            : 30;

        var firstForecast = source
            .Min(row => row.ForecastCompletionAtUtc!.Value.Date);

        var start = firstForecast.AddDays(-Math.Min(7, horizonDays / 4));
        var end = start.AddDays(horizonDays);
        var interval = Math.Max(1, horizonDays / 8);
        var scenarioShift = SelectedScenario switch
        {
            "RECOVERY" => 10,
            "STRESS" => 3,
            _ => 7
        };

        var points = new List<TrajectoryPoint>();

        for (var date = start; date <= end; date = date.AddDays(interval))
        {
            points.Add(new TrajectoryPoint
            {
                Label = date.ToString("dd MMM"),
                Forecast = CompletionPercent(source, date),
                Optimistic = CompletionPercent(
                    source,
                    date.AddDays(scenarioShift)),
                Pessimistic = CompletionPercent(
                    source,
                    date.AddDays(-scenarioShift))
            });
        }

        if (!string.Equals(
                points[^1].Label,
                end.ToString("dd MMM"),
                StringComparison.Ordinal))
        {
            points.Add(new TrajectoryPoint
            {
                Label = end.ToString("dd MMM"),
                Forecast = CompletionPercent(source, end),
                Optimistic = CompletionPercent(
                    source,
                    end.AddDays(scenarioShift)),
                Pessimistic = CompletionPercent(
                    source,
                    end.AddDays(-scenarioShift))
            });
        }

        return points;
    }

    private static double CompletionPercent(
        IReadOnlyCollection<IntelligenceDashboardRow> source,
        DateTime date)
    {
        if (source.Count == 0)
            return 0d;

        var complete = source.Count(row =>
            row.ForecastCompletionAtUtc.HasValue &&
            row.ForecastCompletionAtUtc.Value.Date <= date.Date);

        return Math.Round(complete * 100d / source.Count, 2);
    }

    private IReadOnlyList<ScatterPoint> BuildRiskScatterPoints() =>
        FilteredRows.Select(row => new ScatterPoint
        {
            TaskName = row.TaskName,
            DelayDays = row.ForecastDelayDays,
            RiskScore = decimal.ToDouble(row.RiskScore),
            RiskBand = row.RiskBand,
            Color = NormalizeRiskBand(row.RiskBand) switch
            {
                "critical" => "#ef4444",
                "high" => "#f97316",
                "moderate" => "#eab308",
                _ => "#22c55e"
            }
        }).ToArray();

    private IReadOnlyList<MilestoneForecastItem> BuildMilestoneTimeline()
    {
        var source = FilteredRows
            .Where(row => row.ForecastCompletionAtUtc.HasValue)
            .OrderByDescending(row => row.RiskScore)
            .ThenByDescending(row => row.ForecastDelayDays)
            .Take(5)
            .ToArray();

        if (source.Length == 0)
            return Array.Empty<MilestoneForecastItem>();

        var minimum = source.Min(row =>
            row.ForecastCompletionAtUtc!.Value.Date);
        var maximum = source.Max(row =>
            row.ForecastCompletionAtUtc!.Value.Date);
        var range = Math.Max(1, (maximum - minimum).Days);

        return source.Select(row =>
        {
            var completion = row.ForecastCompletionAtUtc!.Value.Date;
            var left = Math.Clamp(
                (completion - minimum).Days * 100d / range,
                2d,
                96d);
            var width = Math.Clamp(
                100d - left,
                4d,
                35d);

            return new MilestoneForecastItem
            {
                TaskName = row.TaskName,
                CompletionDate = completion,
                RiskBand = row.RiskBand,
                LeftPercent = left,
                WidthPercent = width
            };
        }).ToArray();
    }

    private IReadOnlyList<RecommendationItem> BuildRecommendations() =>
        FilteredRows.Where(IsAtRisk)
            .OrderByDescending(row => row.RiskScore)
            .ThenByDescending(row => row.ForecastDelayDays)
            .Take(4)
            .Select(row =>
            {
                var driver = ClassifyDriver(row.Explanation);
                var title = driver switch
                {
                    "Resource capacity" =>
                        $"Reallocate capacity for {row.TaskName}",
                    "Dependencies" =>
                        $"Resolve dependencies affecting {row.TaskName}",
                    "Approvals" =>
                        $"Accelerate the approval path for {row.TaskName}",
                    "Scope" =>
                        $"Stabilize scope for {row.TaskName}",
                    "Schedule" =>
                        $"Re-baseline the delivery plan for {row.TaskName}",
                    _ =>
                        $"Review execution risk for {row.TaskName}"
                };

                return new RecommendationItem
                {
                    Title = title,
                    Description = string.IsNullOrWhiteSpace(row.Explanation)
                        ? $"The task has a risk score of {row.RiskScore:N1} and a forecast delay of {row.ForecastDelayDays} day(s)."
                        : row.Explanation,
                    Priority = IsRiskBand(row.RiskBand, "Critical")
                        ? "Critical"
                        : "High",
                    CssClass = IsRiskBand(row.RiskBand, "Critical")
                        ? "recommendation-critical"
                        : "recommendation-high"
                };
            })
            .ToArray();

    private IReadOnlyList<RiskDriverItem> BuildRiskDrivers()
    {
        var grouped = FilteredRows
            .Where(row => !string.IsNullOrWhiteSpace(row.Explanation))
            .GroupBy(row => ClassifyDriver(row.Explanation))
            .Select(group => new
            {
                Name = group.Key,
                Weight = group.Sum(row => Math.Max(1m, row.RiskScore))
            })
            .OrderByDescending(item => item.Weight)
            .Take(6)
            .ToArray();

        if (grouped.Length == 0)
            return Array.Empty<RiskDriverItem>();

        var total = grouped.Sum(item => item.Weight);

        return grouped.Select(item => new RiskDriverItem
        {
            Name = item.Name,
            Percentage = total <= 0m
                ? 0m
                : Math.Round(item.Weight * 100m / total, 1)
        }).ToArray();
    }

    private static string ClassifyDriver(string? explanation)
    {
        var text = explanation?.Trim() ?? string.Empty;

        if (ContainsAny(text, "resource", "capacity", "workload", "staff"))
            return "Resource capacity";
        if (ContainsAny(text, "dependency", "predecessor", "blocked"))
            return "Dependencies";
        if (ContainsAny(text, "approval", "decision", "license"))
            return "Approvals";
        if (ContainsAny(text, "scope", "change", "requirement"))
            return "Scope";
        if (ContainsAny(text, "duration", "schedule", "timeline", "delay"))
            return "Schedule";
        if (ContainsAny(text, "quality", "defect", "rework"))
            return "Quality";

        return "Execution variance";
    }

    private static bool ContainsAny(
        string value,
        params string[] tokens) =>
        tokens.Any(token =>
            value.Contains(token, StringComparison.OrdinalIgnoreCase));

    private static bool IsAtRisk(IntelligenceDashboardRow row) =>
        IsRiskBand(row.RiskBand, "Critical") ||
        IsRiskBand(row.RiskBand, "High");

    private static bool IsRiskBand(string? value, string expected) =>
        string.Equals(
            NormalizeRiskBand(value),
            NormalizeRiskBand(expected),
            StringComparison.Ordinal);

    private static string NormalizeRiskBand(string? value) =>
        (value ?? string.Empty).Trim().ToLowerInvariant();

    private static decimal ClampRatio(decimal value) =>
        value > 1m
            ? Math.Clamp(value / 100m, 0m, 1m)
            : Math.Clamp(value, 0m, 1m);

    private static int Percentile90(IEnumerable<int> values)
    {
        var sorted = values.OrderBy(value => value).ToArray();
        if (sorted.Length == 0)
            return 0;

        var index = (int)Math.Ceiling(sorted.Length * 0.90d) - 1;
        return sorted[Math.Clamp(index, 0, sorted.Length - 1)];
    }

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
    protected IReadOnlyList<IntelligenceRankingRow> RankingRows => FilteredRows
        .Select(
            (row, index) =>
                new IntelligenceRankingRow
                {
                    Rank = index + 1,
                    ProjectCode = row.ProjectCode,
                    TaskId = row.TaskId?.Trim() ?? string.Empty,
                    TaskName = row.TaskName,
                    RiskScore = row.RiskScore,
                    RiskBand = row.RiskBand,
                    Confidence = ClampRatio(row.Confidence),

                    CompletionProbability =
                        ClampRatio(
                            row.ForecastCompletionProbability),

                    ForecastCompletionAtUtc =
                        row.ForecastCompletionAtUtc,

                    ForecastDelayDays =
                        row.ForecastDelayDays,

                    BaselineDueAtUtc =
                        row.ForecastCompletionAtUtc.HasValue
                            ? row.ForecastCompletionAtUtc.Value
                                .AddDays(
                                    -row.ForecastDelayDays)
                            : null,

                    ModelVersion =
                        row.ModelVersion,

                    Explanation =
                        row.Explanation
                })
        .ToArray();

    protected IntelligenceRankingRow? SelectedRanking
    {
        get;
        set;
    }

    protected bool RankingReviewVisible
    {
        get;
        set;
    }
    protected void OpenRankingReview(
    IntelligenceRankingRow row)
    {
        ArgumentNullException.ThrowIfNull(row);

        SelectedRanking = row;
        RankingReviewVisible = true;
    }
    protected static string FormatTaskId(string? taskId)
    {
        var normalized = taskId?.Trim();

        if (string.IsNullOrWhiteSpace(normalized))
            return "Not assigned";

        if (normalized.StartsWith(
                "TAS-",
                StringComparison.OrdinalIgnoreCase))
        {
            return normalized;
        }

        if (int.TryParse(
                normalized,
                NumberStyles.Integer,
                CultureInfo.InvariantCulture,
                out var numericTaskId))
        {
            return $"TAS-{numericTaskId:D3}";
        }

        return $"TAS-{normalized}";
    }
    protected void CloseRankingReview()
    {
        RankingReviewVisible = false;
        SelectedRanking = null;
    }

    protected string GetRankingBadgeCss(int rank)
    {
        return rank switch
        {
            1 => "rank-gold",
            2 => "rank-silver",
            3 => "rank-bronze",
            _ => "rank-default"
        };
    }

    protected string GetRiskRingStyle(
        decimal riskScore,
        string? riskBand)
    {
        var normalizedScore =
            Math.Clamp(riskScore, 0m, 100m);

        var scoreText =
            normalizedScore.ToString(
                "0.##",
                CultureInfo.InvariantCulture);

        var color = NormalizeRiskBand(riskBand) switch
        {
            "critical" => "#ef4444",
            "high" => "#f97316",
            "moderate" => "#eab308",
            _ => "#22c55e"
        };

        return
            $"--risk-value:{scoreText}%;" +
            $"--risk-color:{color};";
    }

    protected string GetProgressBarStyle(decimal ratio)
    {
        var percentage =
            ClampRatio(ratio) * 100m;

        return
            $"width:{percentage.ToString(
                "0.##",
                CultureInfo.InvariantCulture)}%;";
    }

    protected string GetDelayCss(int delayDays)
    {
        return delayDays switch
        {
            > 30 => "delay-critical",
            > 0 => "delay-late",
            0 => "delay-on-time",
            _ => "delay-early"
        };
    }

    protected string GetDelayText(int delayDays)
    {
        return delayDays switch
        {
            > 0 => $"+{delayDays:N0} day(s)",
            0 => "On baseline",
            _ => $"{Math.Abs(delayDays):N0} day(s) early"
        };
    }

    protected string FormatRankingDate(DateTime? value)
    {
        return value.HasValue
            ? value.Value
                .ToLocalTime()
                .ToString("dd MMM yyyy")
            : "Not available";
    }

    protected double ScatterXAxisMinimum
    {
        get
        {
            if (RiskScatterPoints is null || RiskScatterPoints.Count == 0)
            {
                return -50d;
            }

            var minimumDelay = RiskScatterPoints.Min(point => point.DelayDays);

            var padding = CalculateScatterAxisPadding(
                RiskScatterPoints.Min(point => point.DelayDays),
                RiskScatterPoints.Max(point => point.DelayDays));

            return FloorToInterval(minimumDelay - padding, ScatterXAxisInterval);
        }
    }

    protected double ScatterXAxisMaximum
    {
        get
        {
            if (RiskScatterPoints is null || RiskScatterPoints.Count == 0)
            {
                return 100d;
            }

            var maximumDelay = RiskScatterPoints.Max(point => point.DelayDays);

            var padding = CalculateScatterAxisPadding(
                RiskScatterPoints.Min(point => point.DelayDays),
                maximumDelay);

            return CeilingToInterval(maximumDelay + padding, ScatterXAxisInterval);
        }
    }

    protected double ScatterXAxisInterval
    {
        get
        {
            if (RiskScatterPoints is null || RiskScatterPoints.Count == 0)
            {
                return 25d;
            }

            var minimumDelay = RiskScatterPoints.Min(point => point.DelayDays);
            var maximumDelay = RiskScatterPoints.Max(point => point.DelayDays);
            var range = Math.Max(1d, maximumDelay - minimumDelay);

            return range switch
            {
                <= 50d => 10d,
                <= 100d => 20d,
                <= 250d => 50d,
                <= 500d => 100d,
                <= 1_000d => 200d,
                <= 2_500d => 500d,
                _ => 1_000d
            };
        }
    }

    private static double CalculateScatterAxisPadding(
        double minimum,
        double maximum)
    {
        var range = Math.Max(1d, maximum - minimum);

        /*
         * Ten percent gives the markers enough visual breathing room.
         * A minimum of 15 days also protects charts with a very narrow range.
         */
        return Math.Max(15d, range * 0.10d);
    }

    private static double FloorToInterval(
        double value,
        double interval)
    {
        if (interval <= 0d)
        {
            return value;
        }

        return Math.Floor(value / interval) * interval;
    }

    private static double CeilingToInterval(
        double value,
        double interval)
    {
        if (interval <= 0d)
        {
            return value;
        }

        return Math.Ceiling(value / interval) * interval;
    }





    protected sealed class IntelligenceRankingRow
    {
        public int Rank { get; init; }

        public string ProjectCode { get; init; } = string.Empty;

        public string TaskId { get; init; } = string.Empty;

        public string TaskName { get; init; } = string.Empty;

        public decimal RiskScore { get; init; }

        public string RiskBand { get; init; } = string.Empty;

        public decimal Confidence { get; init; }

        public decimal CompletionProbability { get; init; }

        public DateTime? ForecastCompletionAtUtc { get; init; }

        public int ForecastDelayDays { get; init; }

        public DateTime? BaselineDueAtUtc { get; init; }

        public string ModelVersion { get; init; } = string.Empty;

        public string Explanation { get; init; } = string.Empty;
    }

    protected sealed record RiskHeatRow(
        string RiskBand,
        IReadOnlyList<RiskHeatCell> Cells);

    protected sealed record RiskHeatCell(
        string DelayBand,
        int Count,
        string CssClass);

    private sealed record DelayBand(
        string Label,
        int Minimum,
        int Maximum);

    protected sealed class TrajectoryPoint
    {
        public string Label { get; init; } = string.Empty;
        public double Forecast { get; init; }
        public double Optimistic { get; init; }
        public double Pessimistic { get; init; }
    }

    protected sealed class ScatterPoint
    {
        public string TaskName { get; init; } = string.Empty;
        public int DelayDays { get; init; }
        public double RiskScore { get; init; }
        public string RiskBand { get; init; } = string.Empty;
        public string Color { get; init; } = string.Empty;
    }

    protected sealed class MilestoneForecastItem
    {
        public string TaskName { get; init; } = string.Empty;
        public DateTime CompletionDate { get; init; }
        public string RiskBand { get; init; } = string.Empty;
        public double LeftPercent { get; init; }
        public double WidthPercent { get; init; }
    }

    protected sealed class RecommendationItem
    {
        public string Title { get; init; } = string.Empty;
        public string Description { get; init; } = string.Empty;
        public string Priority { get; init; } = string.Empty;
        public string CssClass { get; init; } = string.Empty;
    }

    protected sealed class RiskDriverItem
    {
        public string Name { get; init; } = string.Empty;
        public decimal Percentage { get; init; }
    }
}
