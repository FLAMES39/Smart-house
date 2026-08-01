using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Execution.Intelligence.Services;

namespace SmartHouse.Modules.Execution.Application.Services;

public sealed class Stage12IntelligenceGateway
    : IStage12IntelligenceGateway
{
    private const int DashboardTake = 200;

    private readonly IExecutionPredictiveIntelligenceService _intelligence;
    private readonly IExecutionIntelligenceAccessEvaluator _access;
    private readonly ICurrentExecutionActor _currentActor;
    private readonly ILogger<Stage12IntelligenceGateway> _logger;

    public Stage12IntelligenceGateway(
        IExecutionPredictiveIntelligenceService intelligence,
        IExecutionIntelligenceAccessEvaluator access,
        ICurrentExecutionActor currentActor,
        ILogger<Stage12IntelligenceGateway> logger)
    {
        _intelligence = intelligence
            ?? throw new ArgumentNullException(nameof(intelligence));
        _access = access
            ?? throw new ArgumentNullException(nameof(access));
        _currentActor = currentActor
            ?? throw new ArgumentNullException(nameof(currentActor));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<IntelligenceDashboardRow>> GetDashboardAsync(
        CancellationToken cancellationToken = default)
    {
        var actor = await _currentActor.GetAsync(cancellationToken);
        var projectCode = ResolveCurrentProject(actor);

        var dashboard = await _intelligence.GetDashboardAsync(
            actor.DatabaseCode,
            projectCode,
            DashboardTake,
            cancellationToken);

        return dashboard.HighestRiskTasks
            .Select(Map)
            .OrderByDescending(row => row.RiskScore)
            .ThenBy(row => row.ProjectCode, StringComparer.OrdinalIgnoreCase)
            .ThenBy(row => row.TaskId, StringComparer.OrdinalIgnoreCase)
            .ToArray();
    }

    public async Task<CommandFeedback> RunProjectAnalysisAsync(
        string projectCode,
        Guid commandId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(projectCode);

        if (commandId == Guid.Empty)
        {
            return CommandFeedback.Failure(
                "InvalidCommand",
                "A command ID is required to run project intelligence.");
        }

        var normalizedProjectCode = projectCode.Trim();
        var actor = await _currentActor.GetAsync(cancellationToken);

        if (!actor.IsAdministrator &&
            !actor.ProjectCodes.Contains(
                normalizedProjectCode,
                StringComparer.OrdinalIgnoreCase))
        {
            throw new UnauthorizedAccessException(
                "The selected project is outside the current user scope.");
        }

        await _access.DemandOperateAsync(
            actor.DatabaseCode,
            normalizedProjectCode,
            cancellationToken);

        _logger.LogInformation(
            "Stage 12 intelligence analysis requested. DatabaseCode: {DatabaseCode}, ProjectCode: {ProjectCode}, CommandId: {CommandId}, ActorUserId: {ActorUserId}",
            actor.DatabaseCode,
            normalizedProjectCode,
            commandId,
            actor.UserId);

        var summary = await _intelligence.RunAsync(
            actor.DatabaseCode,
            normalizedProjectCode,
            cancellationToken);

        return summary.Status switch
        {
            "Completed" => CommandFeedback.Success(
                "Succeeded",
                $"Intelligence analysis completed for project {normalizedProjectCode}. " +
                $"{summary.TaskCount} task(s) evaluated, " +
                $"{summary.AtRiskTaskCount} at risk and " +
                $"{summary.CriticalTaskCount} critical."),

            "Disabled" => CommandFeedback.Failure(
                "IntelligenceDisabled",
                "Execution intelligence is disabled in the current environment."),

            "SkippedLeaseBusy" => CommandFeedback.Failure(
                "AnalysisAlreadyRunning",
                "Another intelligence analysis is already running for this project."),

            _ => CommandFeedback.Failure(
                "AnalysisNotCompleted",
                $"The intelligence run ended with status '{summary.Status}'.")
        };
    }

    private static string? ResolveCurrentProject(
        ExecutionActor actor)
    {
        var projects = actor.ProjectCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (projects.Length == 1)
            return projects[0];

        if (actor.IsAdministrator)
            return null;

        throw new UnauthorizedAccessException(
            "Select an accessible project before opening execution intelligence.");
    }

    private static IntelligenceDashboardRow Map(
        TaskForecast forecast)
    {
        ArgumentNullException.ThrowIfNull(forecast);

        return new IntelligenceDashboardRow
        {
            ProjectCode = forecast.ProjectCode?.Trim() ?? string.Empty,
            TaskId = forecast.TaskId?.Trim() ?? string.Empty,
            TaskName = string.IsNullOrWhiteSpace(forecast.TaskName)
                ? $"Task {forecast.TaskId}"
                : forecast.TaskName.Trim(),
            RiskScore = forecast.RiskScore,
            RiskBand = forecast.RiskLevel?.Trim() ?? string.Empty,
            Confidence = forecast.ConfidenceScore,
            ForecastCompletionProbability =
                forecast.ForecastCompletionProbability,
            ForecastCompletionAtUtc = forecast.ForecastEndUtc,
            ForecastDelayDays = forecast.ForecastDelayDays,
            CalculatedAtUtc = forecast.CalculatedAtUtc,
            ModelVersion = forecast.ModelVersion?.Trim() ?? string.Empty,
            Explanation = BuildExplanation(forecast)
        };
    }

    private static string BuildExplanation(
        TaskForecast forecast)
    {
        var explanations = forecast.Factors
            .Where(factor =>
                !string.IsNullOrWhiteSpace(factor.Explanation) ||
                !string.IsNullOrWhiteSpace(factor.SignalName))
            .OrderByDescending(factor => Math.Abs(factor.Contribution))
            .Take(3)
            .Select(factor =>
                !string.IsNullOrWhiteSpace(factor.Explanation)
                    ? factor.Explanation.Trim()
                    : factor.SignalName.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (explanations.Length > 0)
            return string.Join(" ", explanations);

        if (forecast.ForecastDelayDays > 0)
        {
            return $"Forecast completion is {forecast.ForecastDelayDays} " +
                   $"day(s) later than the baseline.";
        }

        return $"The task is currently classified as " +
               $"{forecast.RiskLevel ?? "Unknown"} risk.";
    }
}
