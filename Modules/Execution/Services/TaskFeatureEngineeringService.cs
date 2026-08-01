using System.Globalization;
using System.Text.RegularExpressions;
using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class TaskFeatureEngineeringService : ITaskFeatureEngineeringService
{
    private static readonly string[] DateFormats =
    [
        "yyyy-MM-dd", "yyyy/MM/dd", "dd/MM/yyyy", "MM/dd/yyyy",
        "yyyy-MM-dd HH:mm:ss", "yyyy/MM/dd HH:mm:ss", "dd/MM/yyyy HH:mm:ss",
        "yyyy-MM-ddTHH:mm:ss", "O"
    ];

    private readonly ExecutionIntelligenceOptions _options;

    public TaskFeatureEngineeringService(IOptions<ExecutionIntelligenceOptions> options)
    {
        _options = options?.Value ?? throw new ArgumentNullException(nameof(options));
    }

    public TaskIntelligenceFeatures Build(TaskIntelligenceSourceRow source, DateTime calculatedAtUtc)
    {
        ArgumentNullException.ThrowIfNull(source);
        if (string.IsNullOrWhiteSpace(source.ProjectCode)) throw new ArgumentException("Project code is required.", nameof(source));
        if (string.IsNullOrWhiteSpace(source.TaskId)) throw new ArgumentException("Task id is required.", nameof(source));

        var baselineStart = ParseDate(source.BaselineStartText);
        var baselineEnd = ParseDate(source.BaselineEndText);
        var actualStart = ParseDate(source.ActualStartText);
        var actualEnd = ParseDate(source.ActualEndText);
        var progress = Clamp(ParseDecimal(source.ProgressText), 0m, 100m);
        var completed = IsCompleted(source.ExecutionState, source.Status, progress);

        var expectedProgress = CalculateExpectedProgress(baselineStart, baselineEnd, calculatedAtUtc, completed);
        var scheduleVariance = progress - expectedProgress;
        var velocity = CalculateVelocity(source, progress);
        var remaining = Math.Max(0m, 100m - progress);
        var estimatedRemainingDays = velocity > 0.01m ? remaining / velocity : remaining > 0m ? 999m : 0m;
        estimatedRemainingDays = Math.Min(999m, estimatedRemainingDays);

        var daysUntilEnd = baselineEnd.HasValue
            ? (int)Math.Ceiling((baselineEnd.Value.Date - calculatedAtUtc.Date).TotalDays)
            : 0;

        var lastActivity = source.LastExecutionEventAtUtc ?? source.LastChangedAtUtc ?? actualStart ?? baselineStart;
        var daysSinceActivity = lastActivity.HasValue
            ? Math.Max(0, (int)Math.Floor((calculatedAtUtc - EnsureUtc(lastActivity.Value)).TotalDays))
            : _options.StaleActivityDays * 2;

        var dependencyExposure = source.TotalDependencyCount <= 0
            ? 0m
            : Clamp(source.OpenDependencyCount * 100m / source.TotalDependencyCount, 0m, 100m);

        var concentration = source.TotalAssignedUnits <= 0m
            ? source.AssignedResourceCount <= 1 ? 100m : 0m
            : Clamp(source.MaximumSingleResourceUnits * 100m / source.TotalAssignedUnits, 0m, 100m);

        var load = source.ActiveAssignedResourceCount <= 0
            ? source.AssignedResourceCount <= 0 ? 100m : 80m
            : Clamp(source.TotalAssignedUnits * 100m / source.ActiveAssignedResourceCount, 0m, 200m);

        var qualityChecks = new[]
        {
            baselineStart.HasValue, baselineEnd.HasValue,
            !string.IsNullOrWhiteSpace(source.ProgressText),
            !string.IsNullOrWhiteSpace(source.ExecutionState) || !string.IsNullOrWhiteSpace(source.Status),
            source.AssignedResourceCount > 0,
            source.HistoryEventCount >= _options.MinimumHistoryEvents
        };
        var quality = qualityChecks.Count(x => x) * 100m / qualityChecks.Length;

        return new TaskIntelligenceFeatures
        {
            ProjectCode = source.ProjectCode.Trim(),
            TaskId = source.TaskId.Trim(),
            TaskName = string.IsNullOrWhiteSpace(source.TaskName) ? $"Task {source.TaskId}" : source.TaskName.Trim(),
            CalculatedAtUtc = EnsureUtc(calculatedAtUtc),
            BaselineStartUtc = baselineStart,
            BaselineEndUtc = baselineEnd,
            ActualStartUtc = actualStart,
            ActualEndUtc = actualEnd,
            ProgressPercent = progress,
            ExpectedProgressPercent = expectedProgress,
            ScheduleVariancePercent = scheduleVariance,
            ProgressVelocityPerDay = velocity,
            RemainingProgressPercent = remaining,
            EstimatedRemainingDays = estimatedRemainingDays,
            DaysUntilBaselineEnd = daysUntilEnd,
            DaysSinceLastActivity = daysSinceActivity,
            HistoryEventCount = source.HistoryEventCount,
            ReworkEventCount = source.ReworkEventCount,
            BlockEventCount = source.BlockEventCount,
            PauseEventCount = source.PauseEventCount,
            AssignedResourceCount = source.AssignedResourceCount,
            ResourceConcentrationPercent = concentration,
            ResourceLoadPercent = load,
            OpenDependencyCount = source.OpenDependencyCount,
            TotalDependencyCount = source.TotalDependencyCount,
            DependencyExposurePercent = dependencyExposure,
            ExecutionState = source.ExecutionState?.Trim() ?? source.Status?.Trim() ?? string.Empty,
            Priority = source.Priority?.Trim() ?? string.Empty,
            IsBlocked = string.Equals(source.ExecutionState, "Blocked", StringComparison.OrdinalIgnoreCase),
            IsPaused = string.Equals(source.ExecutionState, "Paused", StringComparison.OrdinalIgnoreCase),
            IsCompleted = completed,
            HasReliableHistory = source.HistoryEventCount >= _options.MinimumHistoryEvents,
            DataQualityScore = quality
        };
    }

    private static decimal CalculateExpectedProgress(DateTime? start, DateTime? end, DateTime now, bool completed)
    {
        if (completed) return 100m;
        if (!start.HasValue || !end.HasValue || end <= start) return 0m;
        if (now <= start) return 0m;
        if (now >= end) return 100m;
        return Clamp((decimal)(now - start.Value).TotalSeconds * 100m / (decimal)(end.Value - start.Value).TotalSeconds, 0m, 100m);
    }

    private static decimal CalculateVelocity(TaskIntelligenceSourceRow source, decimal currentProgress)
    {
        if (source.FirstExecutionEventAtUtc.HasValue && source.LastExecutionEventAtUtc.HasValue &&
            source.LastExecutionEventAtUtc > source.FirstExecutionEventAtUtc &&
            source.FirstRecordedProgress.HasValue)
        {
            var days = Math.Max(0.25m, (decimal)(source.LastExecutionEventAtUtc.Value - source.FirstExecutionEventAtUtc.Value).TotalDays);
            return Math.Max(0m, (currentProgress - source.FirstRecordedProgress.Value) / days);
        }
        return 0m;
    }

    private static DateTime? ParseDate(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return null;
        var normalized = value.Trim();
        if (DateTime.TryParseExact(normalized, DateFormats, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out var exact)) return EnsureUtc(exact);
        if (DateTime.TryParse(normalized, CultureInfo.InvariantCulture,
            DateTimeStyles.AllowWhiteSpaces | DateTimeStyles.AssumeLocal, out var parsed)) return EnsureUtc(parsed);
        return null;
    }

    private static decimal ParseDecimal(string? value)
    {
        if (string.IsNullOrWhiteSpace(value)) return 0m;
        var cleaned = Regex.Replace(value, "[^0-9+\\-.,]", string.Empty).Replace(",", string.Empty);
        return decimal.TryParse(cleaned, NumberStyles.Any, CultureInfo.InvariantCulture, out var result) ? result : 0m;
    }

    private static bool IsCompleted(string? executionState, string? status, decimal progress) =>
        string.Equals(executionState, "Completed", StringComparison.OrdinalIgnoreCase) ||
        string.Equals(status, "Completed", StringComparison.OrdinalIgnoreCase) || progress >= 100m;

    private static decimal Clamp(decimal value, decimal min, decimal max) => Math.Min(max, Math.Max(min, value));
    private static DateTime EnsureUtc(DateTime value) => value.Kind == DateTimeKind.Utc ? value : value.ToUniversalTime();
}
