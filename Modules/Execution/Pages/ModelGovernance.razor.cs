using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.Logging;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Security;
using Syncfusion.Blazor.Grids;

namespace SmartHouse.Modules.Execution.Pages;

public abstract class ModelGovernanceBase
    : ComponentBase, IAsyncDisposable
{
    private const int MinimumCommentLength = 10;
    private const int MaximumCommentLength = 2000;
    private readonly CancellationTokenSource _lifetime = new();
    private bool _disposed;
    private bool _reloading;

    [Inject]
    protected IStage12ModelGovernanceGateway Gateway { get; set; } =
        default!;

    [Inject]
    protected IExecutionWorkspaceAccessService AccessService { get; set; } =
        default!;

    [Inject]
    protected ILogger<ModelGovernanceBase> Logger { get; set; } =
        default!;

    protected WorkspaceLoadState LoadState { get; set; } =
        WorkspaceLoadState.Initial;

    protected WorkspaceError? Error { get; set; }
    protected CommandFeedback? Feedback { get; set; }

    protected IReadOnlyList<ModelGovernanceRow> Rows { get; set; } =
        Array.Empty<ModelGovernanceRow>();

    protected ModelGovernanceRow? Selected { get; set; }
    protected ExecutionWorkspaceAccess Access { get; set; } = new();
    protected string DecisionComment { get; set; } = string.Empty;
    protected string SearchText { get; set; } = string.Empty;
    protected string StatusFilter { get; set; } = string.Empty;
    protected bool Busy { get; set; }
    protected bool CreateVersionDialogVisible { get; set; }

    protected IReadOnlyList<FilterOption> StatusOptions { get; } =
    [
        new(string.Empty, "All statuses"),
        new("Active", "Active"),
        new("Approved", "Approved"),
        new("PendingApproval", "Pending approval"),
        new("Draft", "Draft"),
        new("Rejected", "Rejected"),
        new("Retired", "Retired")
    ];

    protected bool IsSelectedDraft =>
        Selected is not null &&
        string.Equals(
            Selected.Status,
            "Draft",
            StringComparison.OrdinalIgnoreCase);

    protected bool IsSelectedPendingApproval =>
        Selected is not null &&
        string.Equals(
            Selected.Status,
            "PendingApproval",
            StringComparison.OrdinalIgnoreCase);

    protected bool HasValidDecisionComment =>
        DecisionComment.Trim().Length >= MinimumCommentLength &&
        DecisionComment.Trim().Length <= MaximumCommentLength;

    protected bool CanSubmitDraft =>
        Access.CanCreate &&
        IsSelectedDraft &&
        !Busy &&
        HasValidDecisionComment;

    protected bool CanDecide =>
        Access.CanApprove &&
        IsSelectedPendingApproval &&
        !Busy &&
        HasValidDecisionComment;

    protected int DecisionCommentCount => DecisionComment?.Length ?? 0;

    protected IReadOnlyList<ModelGovernanceRow> FilteredRows =>
        Rows.Where(MatchesFilters)
            .OrderByDescending(row => row.IsActive)
            .ThenByDescending(row => row.CreatedAtUtc)
            .ThenByDescending(row => row.Version, StringComparer.OrdinalIgnoreCase)
            .ToArray();

    protected int ActiveModelCount =>
        Rows.Count(row => row.IsActive || StatusEquals(row, "Active"));

    protected int DraftModelCount => Rows.Count(row => StatusEquals(row, "Draft"));

    protected int ApprovedVersionCount =>
        Rows.Count(row =>
            StatusEquals(row, "Approved") ||
            StatusEquals(row, "Active"));

    protected int DriftWarningCount =>
        Rows.Count(row =>
            string.Equals(
                row.MetricStatus,
                "Warning",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                row.MetricStatus,
                "Critical",
                StringComparison.OrdinalIgnoreCase) ||
            row.DriftScore is > 0.20m);

    protected decimal EvaluationHealthPercent => CalculateEvaluationHealth();

    protected DateTime? LastReviewUtc =>
        Rows.Count == 0
            ? null
            : Rows.Max(row => row.ApprovedAtUtc ?? row.CreatedAtUtc);

    protected IReadOnlyList<MetricTrendPoint> MetricTrend =>
        Rows.OrderBy(row => row.CreatedAtUtc)
            .Select(row => new MetricTrendPoint
            {
                Version = row.Version,
                Precision = row.Precision.HasValue
                    ? decimal.ToDouble(NormalizeRatio(row.Precision.Value))
                    : null,
                Recall = row.Recall.HasValue
                    ? decimal.ToDouble(NormalizeRatio(row.Recall.Value))
                    : null,
                BrierScore = row.DriftScore.HasValue
                    ? decimal.ToDouble(row.DriftScore.Value)
                    : null
            })
            .ToArray();

    protected IReadOnlyList<DriftTrendPoint> DriftTrend =>
        Rows.Where(row => row.DriftScore.HasValue)
            .OrderBy(row => row.CreatedAtUtc)
            .Select(row => new DriftTrendPoint
            {
                Version = row.Version,
                Score = decimal.ToDouble(row.DriftScore!.Value)
            })
            .ToArray();

    protected IReadOnlyList<ReadinessCheck> ReadinessChecks =>
        BuildReadinessChecks();

    protected decimal DeploymentReadinessPercent
    {
        get
        {
            var checks = ReadinessChecks;
            return checks.Count == 0
                ? 0m
                : Math.Round(
                    checks.Count(check => check.Passed) * 100m / checks.Count,
                    0);
        }
    }

    protected string LastReviewText =>
        LastReviewUtc.HasValue
            ? LastReviewUtc.Value.ToLocalTime().ToString("dd MMM yyyy HH:mm")
            : "Not reviewed";

    protected string SelectedStatusCss => StatusCss(Selected?.Status);

    protected string SelectedMetricStatusCss =>
        MetricStatusCss(Selected?.MetricStatus);

    protected string EvaluationHealthLabel =>
        EvaluationHealthPercent >= 80m
            ? "Healthy"
            : EvaluationHealthPercent >= 60m
                ? "Needs review"
                : "Insufficient";

    protected int PassedReadinessCheckCount =>
        ReadinessChecks.Count(check => check.Passed);

    protected string DeploymentReadinessLabel =>
        DeploymentReadinessPercent >= 80m
            ? "Operationally ready"
            : DeploymentReadinessPercent >= 60m
                ? "Review required"
                : "Not ready";

    protected string SelectedGovernanceStateText =>
        Selected is null
            ? "No model selected"
            : Selected.IsActive
                ? "Production active"
                : Selected.ApprovedAtUtc.HasValue
                    ? $"Approved {FormatDate(Selected.ApprovedAtUtc)}"
                    : Selected.IsDecisionable
                        ? "Awaiting governance decision"
                        : "Governance state unavailable";

    protected override Task OnInitializedAsync() => ReloadAsync();

    protected async Task ReloadAsync()
    {
        if (_disposed || _reloading)
            return;

        _reloading = true;
        LoadState = WorkspaceLoadState.Loading;
        Error = null;

        var selectedModelId = Selected?.ModelId;

        try
        {
            var token = _lifetime.Token;
            Access = await AccessService.GetAsync(token);

            if (!Access.CanReadWorkspace)
            {
                Rows = Array.Empty<ModelGovernanceRow>();
                Selected = null;
                LoadState = WorkspaceLoadState.Unauthorized;
                return;
            }

            Rows = await Gateway.GetModelsAsync(token);

            Selected = selectedModelId.HasValue
                ? Rows.FirstOrDefault(row =>
                    row.ModelId == selectedModelId.Value)
                : Rows.FirstOrDefault(row => row.IsActive) ?? Rows.FirstOrDefault();

            if (Selected is null && Rows.Count > 0)
                Selected = Rows[0];

            LoadState = Rows.Count == 0
                ? WorkspaceLoadState.Empty
                : WorkspaceLoadState.Ready;
        }
        catch (UnauthorizedAccessException ex)
        {
            Rows = Array.Empty<ModelGovernanceRow>();
            Selected = null;
            Error = new WorkspaceError(
                "Model governance access denied",
                ex.Message,
                "AccessDenied");
            LoadState = WorkspaceLoadState.Unauthorized;

            Logger.LogWarning(
                ex,
                "Model governance access was denied.");
        }
        catch (OperationCanceledException)
            when (_lifetime.IsCancellationRequested)
        {
            // Component disposal cancelled the pending load.
        }
        catch (Exception ex)
        {
            Rows = Array.Empty<ModelGovernanceRow>();
            Selected = null;
            Error = new WorkspaceError(
                "Model governance failed",
                "Model governance could not be loaded. " +
                "Review the server logs for the complete failure details.",
                "UnexpectedFailure");
            LoadState = WorkspaceLoadState.Error;

            Logger.LogError(
                ex,
                "Failed to load the Stage 12 model governance workspace.");
        }
        finally
        {
            _reloading = false;
        }
    }

    protected void OnSelected(
        RowSelectEventArgs<ModelGovernanceRow> args)
    {
        Selected = args.Data;
        Feedback = null;
        DecisionComment = string.Empty;
    }

    protected void ClearFilters()
    {
        SearchText = string.Empty;
        StatusFilter = string.Empty;
    }

    protected Task SubmitSelectedDraftAsync() => RunSubmissionAsync();

    protected Task ApproveAsync() => RunDecisionAsync("Approve");

    protected Task RejectAsync() => RunDecisionAsync("Reject");

    protected Task ReturnAsync() => RunDecisionAsync("Return");

    protected Task OpenCreateVersionDialogAsync()
    {
        if (!Access.CanCreate || Selected is null || Busy)
            return Task.CompletedTask;

        Feedback = null;
        CreateVersionDialogVisible = true;
        return Task.CompletedTask;
    }

    protected Task OnCreateVersionDialogVisibleChanged(bool visible)
    {
        CreateVersionDialogVisible = visible;
        return Task.CompletedTask;
    }

    protected async Task OnModelVersionCreatedAsync(
        ModelVersionCreationFeedback result)
    {
        Feedback = result.Succeeded
            ? CommandFeedback.Success(result.Code, result.Message)
            : CommandFeedback.Failure(
                result.Code,
                result.Message,
                result.IsConcurrencyConflict);

        CreateVersionDialogVisible = false;

        if (result.Succeeded || result.IsConcurrencyConflict)
            await ReloadAsync();
    }

    protected string StatusCss(string? status) =>
        (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "active" => "governance-status-active",
            "approved" => "governance-status-approved",
            "pendingapproval" => "governance-status-pending",
            "draft" => "governance-status-draft",
            "rejected" => "governance-status-rejected",
            "retired" => "governance-status-retired",
            _ => "governance-status-neutral"
        };

    protected string MetricStatusCss(string? status) =>
        (status ?? string.Empty).Trim().ToLowerInvariant() switch
        {
            "healthy" => "metric-status-good",
            "good" => "metric-status-good",
            "warning" => "metric-status-warning",
            "critical" => "metric-status-critical",
            "poor" => "metric-status-critical",
            _ => "metric-status-unknown"
        };

    protected string FormatRatio(decimal? value) =>
        value.HasValue
            ? NormalizeRatio(value.Value).ToString("P1")
            : "Not evaluated";

    protected string FormatMetric(decimal? value, string format = "0.000") =>
        value.HasValue ? value.Value.ToString(format) : "—";

    protected string FormatDate(DateTime? value) =>
        value.HasValue
            ? value.Value.ToLocalTime().ToString("dd MMM yyyy HH:mm")
            : "—";

    private async Task RunSubmissionAsync()
    {
        if (!CanSubmitDraft || Selected is null || _disposed)
            return;

        Busy = true;
        Error = null;
        Feedback = null;

        var commandId = Guid.NewGuid();
        var selected = Selected;

        try
        {
            Feedback = await Gateway.SubmitForApprovalAsync(
                selected.ModelId,
                selected.RowVersion,
                DecisionComment,
                commandId,
                _lifetime.Token);

            if (Feedback.Succeeded)
            {
                DecisionComment = string.Empty;
                await ReloadAsync();
            }
            else if (Feedback.IsConcurrencyConflict)
            {
                await ReloadAsync();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Feedback = CommandFeedback.Failure("AccessDenied", ex.Message);
            Logger.LogWarning(
                ex,
                "Model governance submission was denied. ModelVersionId: {ModelVersionId}, CommandId: {CommandId}",
                selected.ModelId,
                commandId);
        }
        catch (OperationCanceledException) when (_lifetime.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            Feedback = CommandFeedback.Failure(
                "UnexpectedFailure",
                "The model version could not be submitted for approval.");
            Logger.LogError(
                ex,
                "Model governance submission failed. ModelVersionId: {ModelVersionId}, CommandId: {CommandId}",
                selected.ModelId,
                commandId);
        }
        finally
        {
            Busy = false;
        }
    }

    private async Task RunDecisionAsync(string decision)
    {
        if (!CanDecide || Selected is null || _disposed)
            return;

        Busy = true;
        Error = null;
        Feedback = null;

        var commandId = Guid.NewGuid();
        var selected = Selected;

        try
        {
            Feedback = decision switch
            {
                "Approve" => await Gateway.ApproveAsync(
                    selected.ModelId,
                    selected.RowVersion,
                    DecisionComment,
                    commandId,
                    _lifetime.Token),
                "Reject" => await Gateway.RejectAsync(
                    selected.ModelId,
                    selected.RowVersion,
                    DecisionComment,
                    commandId,
                    _lifetime.Token),
                "Return" => await Gateway.ReturnAsync(
                    selected.ModelId,
                    selected.RowVersion,
                    DecisionComment,
                    commandId,
                    _lifetime.Token),
                _ => CommandFeedback.Failure(
                    "InvalidDecision",
                    "Unsupported model governance decision.")
            };

            if (Feedback.Succeeded)
            {
                DecisionComment = string.Empty;
                await ReloadAsync();
            }
            else if (Feedback.IsConcurrencyConflict)
            {
                await ReloadAsync();
            }
        }
        catch (UnauthorizedAccessException ex)
        {
            Feedback = CommandFeedback.Failure(
                "AccessDenied",
                ex.Message);

            Logger.LogWarning(
                ex,
                "Model governance decision was denied. ModelVersionId: {ModelVersionId}, CommandId: {CommandId}",
                selected.ModelId,
                commandId);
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
                "The model decision failed unexpectedly. " +
                "Review the server logs before retrying.");

            Logger.LogError(
                ex,
                "Model governance decision failed. ModelVersionId: {ModelVersionId}, CommandId: {CommandId}, Decision: {Decision}",
                selected.ModelId,
                commandId,
                decision);
        }
        finally
        {
            Busy = false;
        }
    }

    private bool MatchesFilters(ModelGovernanceRow row)
    {
        if (!string.IsNullOrWhiteSpace(StatusFilter) &&
            !string.Equals(
                row.Status,
                StatusFilter,
                StringComparison.OrdinalIgnoreCase))
        {
            return false;
        }

        if (string.IsNullOrWhiteSpace(SearchText))
            return true;

        var search = SearchText.Trim();

        return row.Name.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.ModelCode.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.Version.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase) ||
               row.Status.Contains(
                   search,
                   StringComparison.OrdinalIgnoreCase);
    }

    private decimal CalculateEvaluationHealth()
    {
        var evaluated = Rows
            .Where(row =>
                row.Precision.HasValue ||
                row.Recall.HasValue ||
                row.DriftScore.HasValue)
            .ToArray();

        if (evaluated.Length == 0)
            return 0m;

        var scores = evaluated.Select(row =>
        {
            var parts = new List<decimal>();

            if (row.Precision.HasValue)
                parts.Add(NormalizeRatio(row.Precision.Value));
            if (row.Recall.HasValue)
                parts.Add(NormalizeRatio(row.Recall.Value));
            if (row.DriftScore.HasValue)
            {
                parts.Add(Math.Clamp(
                    1m - row.DriftScore.Value,
                    0m,
                    1m));
            }

            return parts.Count == 0 ? 0m : parts.Average();
        });

        return Math.Round(scores.Average() * 100m, 0);
    }

    private IReadOnlyList<ReadinessCheck> BuildReadinessChecks()
    {
        if (Selected is null)
            return Array.Empty<ReadinessCheck>();

        return
        [
            new ReadinessCheck(
                "Evaluation health",
                Selected.Precision.HasValue && Selected.Recall.HasValue,
                Selected.Precision.HasValue && Selected.Recall.HasValue
                    ? "Precision and recall are available."
                    : "Precision and recall must be evaluated."),
            new ReadinessCheck(
                "Precision threshold",
                Selected.Precision.HasValue &&
                NormalizeRatio(Selected.Precision.Value) >= 0.70m,
                Selected.Precision.HasValue
                    ? $"Current precision is {NormalizeRatio(Selected.Precision.Value):P1}."
                    : "Precision is unavailable."),
            new ReadinessCheck(
                "Recall threshold",
                Selected.Recall.HasValue &&
                NormalizeRatio(Selected.Recall.Value) >= 0.60m,
                Selected.Recall.HasValue
                    ? $"Current recall is {NormalizeRatio(Selected.Recall.Value):P1}."
                    : "Recall is unavailable."),
            new ReadinessCheck(
                "Drift within threshold",
                Selected.DriftScore.HasValue &&
                Selected.DriftScore.Value <= 0.20m,
                Selected.DriftScore.HasValue
                    ? $"Current Brier/drift score is {Selected.DriftScore.Value:0.000}."
                    : "Drift score is unavailable."),
            new ReadinessCheck(
                "Evaluation sample",
                Selected.MetricSampleSize is > 0,
                Selected.MetricSampleSize is > 0
                    ? $"Evaluation contains {Selected.MetricSampleSize:N0} samples."
                    : "A valid evaluation sample is required."),
            new ReadinessCheck(
                "Governance approval",
                Selected.ApprovedAtUtc.HasValue ||
                Selected.IsDecisionable,
                Selected.ApprovedAtUtc.HasValue
                    ? $"Approved on {Selected.ApprovedAtUtc.Value.ToLocalTime():dd MMM yyyy}."
                    : Selected.IsDecisionable
                        ? "The model is available for an authorized decision."
                        : "The model is not currently decisionable.")
        ];
    }

    private static bool StatusEquals(
        ModelGovernanceRow row,
        string status) =>
        string.Equals(
            row.Status,
            status,
            StringComparison.OrdinalIgnoreCase);

    private static decimal NormalizeRatio(decimal value) =>
        value > 1m
            ? Math.Clamp(value / 100m, 0m, 1m)
            : Math.Clamp(value, 0m, 1m);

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

    protected sealed class MetricTrendPoint
    {
        public string Version { get; init; } = string.Empty;
        public double? Precision { get; init; }
        public double? Recall { get; init; }
        public double? BrierScore { get; init; }
    }

    protected sealed class DriftTrendPoint
    {
        public string Version { get; init; } = string.Empty;
        public double Score { get; init; }
    }

    protected sealed record ReadinessCheck(
        string Name,
        bool Passed,
        string Detail);
}
