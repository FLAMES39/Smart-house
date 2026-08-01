//using SmartHouse.Modules.Execution.Intelligence.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Services;

public sealed class IntelligenceRecommendationEngine : IIntelligenceRecommendationEngine
{
    public IReadOnlyList<IntelligenceRecommendation> Build(TaskForecast forecast, TaskIntelligenceFeatures f, int maximumRecommendations)
    {
        var result = new List<IntelligenceRecommendation>();
        void Add(string code, string title, string description, string priority, string? role = null)
        {
            if (result.Count >= maximumRecommendations) return;
            result.Add(new IntelligenceRecommendation
            {
                RecommendationId = Guid.NewGuid(), ForecastId = forecast.ForecastId,
                DatabaseCode = forecast.DatabaseCode, ProjectCode = forecast.ProjectCode, TaskId = forecast.TaskId,
                RecommendationCode = code, Title = title, Description = description,
                Priority = priority, SuggestedOwnerRoleCode = role,
                CreatedAtUtc = forecast.CalculatedAtUtc, ExpiresAtUtc = forecast.CalculatedAtUtc.AddDays(14)
            });
        }

        if (f.IsBlocked) Add("ResolveBlocker", "Resolve the active blocker", "Review the lifecycle reason, assign an owner and record an expected resolution time.", "Critical", "PROJECT_MANAGER");
        if (f.OpenDependencyCount > 0) Add("ClearDependencies", "Clear open dependency exposure", $"Resolve or formally re-plan {f.OpenDependencyCount} open dependency item(s).", f.DependencyExposurePercent >= 50m ? "High" : "Medium", "PROJECT_MANAGER");
        if (f.ProgressVelocityPerDay <= 0.01m && f.RemainingProgressPercent > 0m) Add("RestoreVelocity", "Restore measurable delivery velocity", "Confirm active assignments, next deliverable and a near-term progress checkpoint.", "High", "DELIVERY_MANAGER");
        if (f.ResourceLoadPercent > 120m) Add("RebalanceResources", "Rebalance overloaded assignments", $"Current estimated assignment load is {f.ResourceLoadPercent:N1}%. Review capacity and split work where possible.", "High", "RESOURCE_MANAGER");
        if (f.ResourceConcentrationPercent > 80m && f.AssignedResourceCount > 1) Add("ReduceConcentration", "Reduce single-resource dependency", "Transfer knowledge or add a secondary accountable resource to reduce continuity risk.", "Medium", "RESOURCE_MANAGER");
        if (f.DaysSinceLastActivity >= 7) Add("RequestStatusUpdate", "Request an execution status update", $"No execution activity has been recorded for {f.DaysSinceLastActivity} day(s).", "Medium", "PROJECT_MANAGER");
        if (f.ReworkEventCount > 0) Add("PreventRework", "Address recurring rework drivers", "Review verification feedback and strengthen acceptance criteria before the next completion submission.", "Medium", "QUALITY_MANAGER");
        if (forecast.ForecastDelayDays > 0) Add("ReplanForecast", "Approve a controlled schedule recovery plan", $"Current forecast is {forecast.ForecastDelayDays} day(s) beyond baseline. Record recovery actions or an approved re-baseline decision.", forecast.ForecastDelayDays >= 14 ? "Critical" : "High", "PROJECT_MANAGER");
        if (f.DataQualityScore < 70m) Add("ImproveDataQuality", "Complete missing execution data", "Add reliable baseline dates, assignments and progress history to improve forecast confidence.", "Low", "PROJECT_MANAGER");
        return result;
    }
}
