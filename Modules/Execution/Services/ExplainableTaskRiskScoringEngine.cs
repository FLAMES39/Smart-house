using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class ExplainableTaskRiskScoringEngine
    : ITaskRiskScoringEngine
{
    public TaskForecast Score(
        string databaseCode,
        Guid runId,
        TaskIntelligenceFeatures features,
        string modelVersion)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);

        ArgumentNullException.ThrowIfNull(features);

        ArgumentException.ThrowIfNullOrWhiteSpace(
            modelVersion);

        if (features.IsCompleted)
        {
            return new TaskForecast
            {
                ForecastId = Guid.NewGuid(),
                RunId = runId,
                DatabaseCode = databaseCode.Trim(),
                ProjectCode = features.ProjectCode,
                TaskId = features.TaskId,
                TaskName = features.TaskName,
                CalculatedAtUtc =
                    features.CalculatedAtUtc,
                BaselineEndUtc =
                    features.BaselineEndUtc,
                ForecastEndUtc =
                    features.ActualEndUtc ??
                    features.CalculatedAtUtc,
                ForecastCompletionProbability = 100m,
                RiskScore = 0m,
                RiskLevel =
                    ExecutionIntelligenceConstants
                        .RiskLevel.Low,
                ForecastStatus =
                    ExecutionIntelligenceConstants
                        .ForecastStatus.Completed,
                ForecastDelayDays = 0,
                ConfidenceScore = Math.Max(
                    70m,
                    features.DataQualityScore),
                ModelVersion = modelVersion.Trim(),
                Factors = Array.Empty<RiskFactor>()
            };
        }

        var factors = new List<RiskFactor>();

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.SchedulePressure,
            "Schedule pressure",
            Math.Max(
                0m,
                -features.ScheduleVariancePercent),
            Normalize(
                Math.Max(
                    0m,
                    -features.ScheduleVariancePercent),
                60m),
            0.24m,
            $"Progress is " +
            $"{Math.Abs(Math.Min(0m, features.ScheduleVariancePercent)):N1}% " +
            $"behind the time-phased baseline.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.ProgressVelocity,
            "Progress velocity",
            features.ProgressVelocityPerDay,
            1m - Normalize(
                features.ProgressVelocityPerDay,
                4m),
            0.18m,
            features.ProgressVelocityPerDay <= 0.01m
                ? "No measurable forward progress velocity is available."
                : $"Observed velocity is " +
                  $"{features.ProgressVelocityPerDay:N2}% per day.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.DependencyExposure,
            "Dependency exposure",
            features.DependencyExposurePercent,
            Normalize(
                features.DependencyExposurePercent,
                100m),
            0.13m,
            $"{features.OpenDependencyCount} of " +
            $"{features.TotalDependencyCount} dependencies remain open.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.BlockedState,
            "Blocked execution state",
            features.IsBlocked ? 1m : 0m,
            features.IsBlocked ? 1m : 0m,
            0.12m,
            features.IsBlocked
                ? "Task is currently blocked."
                : "Task is not blocked.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.PausedState,
            "Paused execution state",
            features.IsPaused ? 1m : 0m,
            features.IsPaused ? 1m : 0m,
            0.06m,
            features.IsPaused
                ? "Task is currently paused."
                : "Task is not paused.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.ReworkFrequency,
            "Rework frequency",
            features.ReworkEventCount,
            Normalize(
                features.ReworkEventCount,
                3m),
            0.08m,
            $"{features.ReworkEventCount} rework event(s) " +
            "have been recorded.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.StaleActivity,
            "Stale activity",
            features.DaysSinceLastActivity,
            Normalize(
                features.DaysSinceLastActivity,
                14m),
            0.08m,
            $"Last execution activity was " +
            $"{features.DaysSinceLastActivity} day(s) ago.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.ResourceConcentration,
            "Resource concentration",
            features.ResourceConcentrationPercent,
            Normalize(
                Math.Max(
                    0m,
                    features.ResourceConcentrationPercent -
                    50m),
                50m),
            0.04m,
            $"Largest assignment carries " +
            $"{features.ResourceConcentrationPercent:N1}% " +
            "of allocated units.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.ResourceOverload,
            "Resource load",
            features.ResourceLoadPercent,
            Normalize(
                Math.Max(
                    0m,
                    features.ResourceLoadPercent -
                    100m),
                100m),
            0.04m,
            $"Estimated assignment load is " +
            $"{features.ResourceLoadPercent:N1}%.");

        Add(
            factors,
            ExecutionIntelligenceConstants
                .SignalCode.DataQuality,
            "Data quality uncertainty",
            features.DataQualityScore,
            1m - Normalize(
                features.DataQualityScore,
                100m),
            0.03m,
            $"Predictive data quality score is " +
            $"{features.DataQualityScore:N1}/100.");

        var risk = Clamp(
            factors.Sum(factor =>
                factor.Contribution) * 100m,
            0m,
            100m);

        var probability = Clamp(
            100m - risk * 0.90m,
            1m,
            99m);

        var confidence = Clamp(
            35m +
            features.DataQualityScore * 0.55m +
            Math.Min(
                10m,
                Convert.ToDecimal(
                    features.HistoryEventCount)),
            25m,
            98m);

        var remainingDays =
            features.EstimatedRemainingDays;

        if (remainingDays >= 999m)
        {
            remainingDays =
                Math.Max(
                    1m,
                    features.RemainingProgressPercent /
                    2m)
                *
                (1m + risk / 100m);
        }
        else
        {
            remainingDays *=
                1m + risk / 120m;
        }

        var limitedRemainingDays =
            Math.Min(
                3650m,
                remainingDays);

        var forecastEnd =
            features.CalculatedAtUtc.AddDays(
                Convert.ToDouble(
                    limitedRemainingDays));

        var delayDays =
            features.BaselineEndUtc.HasValue
                ? Math.Max(
                    0,
                    (int)Math.Ceiling(
                        (forecastEnd.Date -
                         features.BaselineEndUtc
                             .Value.Date)
                        .TotalDays))
                : 0;

        var riskLevel =
            risk >= 75m
                ? ExecutionIntelligenceConstants
                    .RiskLevel.Critical
                : risk >= 50m
                    ? ExecutionIntelligenceConstants
                        .RiskLevel.High
                    : risk >= 25m
                        ? ExecutionIntelligenceConstants
                            .RiskLevel.Moderate
                        : ExecutionIntelligenceConstants
                            .RiskLevel.Low;

        var forecastStatus =
            delayDays > 0
                ? ExecutionIntelligenceConstants
                    .ForecastStatus.ForecastLate
                : risk >= 50m
                    ? ExecutionIntelligenceConstants
                        .ForecastStatus.AtRisk
                    : ExecutionIntelligenceConstants
                        .ForecastStatus.OnTrack;

        return new TaskForecast
        {
            ForecastId = Guid.NewGuid(),
            RunId = runId,
            DatabaseCode = databaseCode.Trim(),
            ProjectCode = features.ProjectCode,
            TaskId = features.TaskId,
            TaskName = features.TaskName,
            CalculatedAtUtc =
                features.CalculatedAtUtc,
            BaselineEndUtc =
                features.BaselineEndUtc,
            ForecastEndUtc = forecastEnd,
            ForecastCompletionProbability =
                probability,
            RiskScore = risk,
            RiskLevel = riskLevel,
            ForecastStatus = forecastStatus,
            ForecastDelayDays = delayDays,
            ConfidenceScore = confidence,
            ModelVersion = modelVersion.Trim(),
            Factors = factors
                .OrderByDescending(factor =>
                    factor.Contribution)
                .ToArray()
        };
    }

    private static void Add(
        ICollection<RiskFactor> factors,
        string code,
        string name,
        decimal rawValue,
        decimal normalizedValue,
        decimal weight,
        string explanation)
    {
        ArgumentNullException.ThrowIfNull(factors);
        ArgumentException.ThrowIfNullOrWhiteSpace(code);
        ArgumentException.ThrowIfNullOrWhiteSpace(name);

        var normalized =
            Clamp(
                normalizedValue,
                0m,
                1m);

        factors.Add(
            new RiskFactor
            {
                SignalCode = code.Trim(),
                SignalName = name.Trim(),
                RawValue = rawValue,
                NormalizedValue = normalized,
                Weight = weight,
                Contribution =
                    normalized * weight,
                Explanation =
                    explanation?.Trim() ??
                    string.Empty
            });
    }

    private static decimal Normalize(
        decimal value,
        decimal ceiling)
    {
        return ceiling <= 0m
            ? 0m
            : Clamp(
                value / ceiling,
                0m,
                1m);
    }

    private static decimal Clamp(
        decimal value,
        decimal minimum,
        decimal maximum)
    {
        return Math.Min(
            maximum,
            Math.Max(
                minimum,
                value));
    }
}