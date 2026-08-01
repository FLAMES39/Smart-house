using Microsoft.AspNetCore.Components;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Components.ModelGovernance;

public partial class CreateModelVersionDialog : ComponentBase
{
    private Guid _loadedBaseModelVersionId;

    [Inject]
    private IStage12ModelGovernanceGateway Gateway { get; set; } = default!;

    [Parameter]
    public bool Visible { get; set; }

    [Parameter]
    public EventCallback<bool> VisibleChanged { get; set; }

    [Parameter]
    public Guid BaseModelVersionId { get; set; }

    [Parameter]
    public EventCallback<ModelVersionCreationFeedback> Completed { get; set; }

    protected ModelVersionEditorData? Editor { get; private set; }
    protected ModelGovernanceWorkflowPreview? WorkflowPreview { get; private set; }
    protected List<WeightEditorItem> WeightItems { get; } = [];

    protected int CurrentStep { get; private set; } = 1;
    protected int HighestAccessibleStep { get; private set; } = 1;
    protected bool Loading { get; private set; }
    protected bool Saving { get; private set; }
    protected bool Submitting { get; private set; }
    protected string ErrorMessage { get; private set; } = string.Empty;

    protected string NewVersion { get; set; } = string.Empty;
    protected string FeatureSchemaVersion { get; set; } = string.Empty;
    protected string Algorithm { get; set; } = string.Empty;
    protected DateTime EffectiveFromUtc { get; set; }
    protected DateTime? EffectiveToUtc { get; set; }
    protected string Justification { get; set; } = string.Empty;
    protected decimal ModerateThreshold { get; set; }
    protected decimal HighThreshold { get; set; }
    protected decimal CriticalThreshold { get; set; }

    protected IReadOnlyList<WizardStep> Steps { get; } =
    [
        new(1, "Identity", "Define version identity"),
        new(2, "Configuration", "Weights, thresholds and parameters"),
        new(3, "Validation & Simulation", "Validate supported evidence"),
        new(4, "Governance Review", "Compare and review changes"),
        new(5, "Submit Workflow", "Route for approval")
    ];

    protected decimal WeightTotal => WeightItems.Sum(item => item.NewWeight);
    protected bool WeightsValid => WeightTotal is >= 0.999m and <= 1.001m;

    protected bool ThresholdsValid =>
        ModerateThreshold >= 0m &&
        ModerateThreshold < HighThreshold &&
        HighThreshold < CriticalThreshold &&
        CriticalThreshold <= 100m;

    protected bool EffectivePeriodValid =>
        !EffectiveToUtc.HasValue || EffectiveToUtc.Value > EffectiveFromUtc;

    protected bool IdentityValid =>
        Editor is not null &&
        !string.IsNullOrWhiteSpace(NewVersion) &&
        !string.Equals(
            NewVersion.Trim(),
            Editor.BaseVersion,
            StringComparison.OrdinalIgnoreCase) &&
        !string.IsNullOrWhiteSpace(FeatureSchemaVersion) &&
        !string.IsNullOrWhiteSpace(Algorithm) &&
        EffectiveFromUtc != default &&
        EffectivePeriodValid &&
        Justification.Trim().Length is >= 10 and <= 2000;

    protected bool FeatureCodesValid =>
        WeightItems.Count > 0 &&
        WeightItems.All(item =>
            !string.IsNullOrWhiteSpace(item.FeatureCode) &&
            item.NewWeight is >= 0m and <= 1m) &&
        WeightItems
            .GroupBy(item => item.FeatureCode.Trim(), StringComparer.OrdinalIgnoreCase)
            .All(group => group.Count() == 1);

    protected bool ConfigurationValid =>
        FeatureCodesValid && WeightsValid && ThresholdsValid;

    protected bool CanSaveDraft =>
        Editor is not null && IdentityValid && ConfigurationValid;

    protected bool CanSubmit =>
        CanSaveDraft && WorkflowPreview?.IsConfigured == true;

    protected bool CanAdvanceCurrentStep => CurrentStep switch
    {
        1 => IdentityValid,
        2 => ConfigurationValid,
        3 => ValidationChecks.All(check => check.Passed),
        4 => CanSaveDraft,
        _ => false
    };
    protected string GetStepStateClass(int stepNumber)
    {
        if (stepNumber == CurrentStep)
            return "is-active";

        if (stepNumber < CurrentStep || stepNumber < HighestAccessibleStep)
            return "is-complete";

        return "is-upcoming";
    }
    protected int ChangedWeightCount =>
        WeightItems.Count(item => item.Change != 0m);

    protected int ChangedThresholdCount
    {
        get
        {
            if (Editor is null)
                return 0;

            var count = 0;
            if (Editor.ModerateThreshold != ModerateThreshold) count++;
            if (Editor.HighThreshold != HighThreshold) count++;
            if (Editor.CriticalThreshold != CriticalThreshold) count++;
            return count;
        }
    }

    protected bool SchemaChanged =>
        Editor is not null &&
        !string.Equals(
            Editor.FeatureSchemaVersion,
            FeatureSchemaVersion,
            StringComparison.OrdinalIgnoreCase);

    protected bool AlgorithmChanged =>
        Editor is not null &&
        !string.Equals(
            Editor.Algorithm,
            Algorithm,
            StringComparison.OrdinalIgnoreCase);

    protected IReadOnlyList<ValidationCheck> ValidationChecks =>
    [
        new(
            "Version identity",
            !string.IsNullOrWhiteSpace(NewVersion) &&
            Editor is not null &&
            !string.Equals(NewVersion.Trim(), Editor.BaseVersion, StringComparison.OrdinalIgnoreCase),
            "The proposed version must be present and different from the base version."),
        new(
            "Required identity fields",
            IdentityValid,
            "Schema, algorithm, effective dates, and justification must be valid."),
        new(
            "Feature definitions",
            FeatureCodesValid,
            "Feature codes must be unique and every weight must be between 0 and 1."),
        new(
            "Weight total",
            WeightsValid,
            $"The proposed weights currently total {WeightTotal:0.0000}. Required total: 1.0000."),
        new(
            "Risk thresholds",
            ThresholdsValid,
            "Thresholds must satisfy 0 ≤ Moderate < High < Critical ≤ 100."),
        new(
            "Effective period",
            EffectivePeriodValid,
            "Effective To must be empty or later than Effective From."),
        new(
            "Approval workflow",
            WorkflowPreview?.IsConfigured == true,
            WorkflowPreview?.IsConfigured == true
                ? $"Workflow '{WorkflowPreview.WorkflowName}' contains {WorkflowPreview.ApprovalLevels} approval level(s)."
                : "No active model-governance workflow is configured.")
    ];

    protected int ReadinessPercent
    {
        get
        {
            var checks = ValidationChecks;
            return checks.Count == 0
                ? 0
                : (int)Math.Round(
                    checks.Count(check => check.Passed) * 100d / checks.Count,
                    MidpointRounding.AwayFromZero);
        }
    }

    protected string ReadinessLabel => ReadinessPercent switch
    {
        100 => "Ready",
        >= 80 => "Strong",
        >= 60 => "Review",
        _ => "Incomplete"
    };

    protected override async Task OnParametersSetAsync()
    {
        if (!Visible || BaseModelVersionId == Guid.Empty)
            return;

        if (_loadedBaseModelVersionId == BaseModelVersionId && Editor is not null)
            return;

        await LoadAsync();
    }

    private async Task LoadAsync()
    {
        Loading = true;
        ErrorMessage = string.Empty;

        try
        {
            var editorTask = Gateway.GetVersionEditorAsync(BaseModelVersionId);
            var workflowTask = Gateway.GetWorkflowPreviewAsync();

            await Task.WhenAll(editorTask, workflowTask);

            Editor = await editorTask;
            WorkflowPreview = await workflowTask;

            if (Editor is null)
            {
                ErrorMessage = "The selected base model version could not be loaded.";
                return;
            }

            _loadedBaseModelVersionId = BaseModelVersionId;
            ResetFromEditor();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            Loading = false;
        }
    }

    private void ResetFromEditor()
    {
        if (Editor is null)
            return;

        CurrentStep = 1;
        HighestAccessibleStep = 1;
        NewVersion = SuggestNextVersion(Editor.BaseVersion);
        FeatureSchemaVersion = Editor.FeatureSchemaVersion;
        Algorithm = Editor.Algorithm;
        EffectiveFromUtc = DateTime.UtcNow;
        EffectiveToUtc = null;
        Justification = string.Empty;
        ModerateThreshold = Editor.ModerateThreshold;
        HighThreshold = Editor.HighThreshold;
        CriticalThreshold = Editor.CriticalThreshold;

        WeightItems.Clear();
        WeightItems.AddRange(Editor.Weights.Select(weight => new WeightEditorItem
        {
            FeatureCode = weight.FeatureCode,
            DisplayName = weight.DisplayName,
            BaseWeight = weight.BaseWeight,
            NewWeight = weight.NewWeight
        }));
    }

    protected void NextStep()
    {
        if (!CanAdvanceCurrentStep || CurrentStep >= 5)
            return;

        CurrentStep++;
        HighestAccessibleStep = Math.Max(HighestAccessibleStep, CurrentStep);
    }

    protected void PreviousStep()
    {
        if (CurrentStep > 1)
            CurrentStep--;
    }

    protected void NavigateToStep(int step)
    {
        if (step < 1 || step > HighestAccessibleStep)
            return;

        CurrentStep = step;
    }

    protected string StepCss(int step)
    {
        if (step == CurrentStep)
            return "active";
        if (step < CurrentStep || step < HighestAccessibleStep)
            return "completed";
        return string.Empty;
    }

    protected void ResetWeights()
    {
        if (Editor is null)
            return;

        foreach (var item in WeightItems)
        {
            var original = Editor.Weights.FirstOrDefault(weight =>
                string.Equals(
                    weight.FeatureCode,
                    item.FeatureCode,
                    StringComparison.OrdinalIgnoreCase));

            if (original is not null)
                item.NewWeight = original.BaseWeight;
        }
    }

    protected void AddFeature()
    {
        var suffix = WeightItems.Count + 1;
        WeightItems.Add(new WeightEditorItem
        {
            FeatureCode = $"NewFeature{suffix}",
            DisplayName = $"New Feature {suffix}",
            BaseWeight = 0m,
            NewWeight = 0m
        });
    }

    protected void RemoveWeight(WeightEditorItem item)
    {
        if (WeightItems.Count <= 1)
            return;

        WeightItems.Remove(item);
    }

    protected Task SaveDraftAsync() => PersistAsync(submitForApproval: false);

    protected Task SubmitForApprovalAsync() => PersistAsync(submitForApproval: true);

    private async Task PersistAsync(bool submitForApproval)
    {
        if (Saving || Editor is null)
            return;

        if (submitForApproval && !CanSubmit)
            return;

        if (!submitForApproval && !CanSaveDraft)
            return;

        Saving = true;
        Submitting = submitForApproval;
        ErrorMessage = string.Empty;

        try
        {
            var result = await Gateway.CreateVersionAsync(
                new CreateModelVersionWorkspaceRequest
                {
                    CommandId = Guid.NewGuid(),
                    BaseModelVersionId = Editor.BaseModelVersionId,
                    NewVersion = NewVersion.Trim(),
                    FeatureSchemaVersion = FeatureSchemaVersion.Trim(),
                    Algorithm = Algorithm.Trim(),
                    Weights = WeightItems.Select(item => new ModelWeightEditorRow
                    {
                        FeatureCode = item.FeatureCode.Trim(),
                        DisplayName = item.DisplayName.Trim(),
                        BaseWeight = item.BaseWeight,
                        NewWeight = item.NewWeight
                    }).ToArray(),
                    ModerateThreshold = ModerateThreshold,
                    HighThreshold = HighThreshold,
                    CriticalThreshold = CriticalThreshold,
                    EffectiveFromUtc = EffectiveFromUtc,
                    EffectiveToUtc = EffectiveToUtc,
                    Justification = Justification.Trim(),
                    SubmitForApproval = submitForApproval
                });

            if (!result.Succeeded)
            {
                ErrorMessage = result.Message;
                return;
            }

            await Completed.InvokeAsync(result);
            await CloseAsync();
        }
        catch (Exception ex)
        {
            ErrorMessage = ex.Message;
        }
        finally
        {
            Saving = false;
            Submitting = false;
        }
    }

    protected async Task CloseAsync()
    {
        if (Saving)
            return;

        await VisibleChanged.InvokeAsync(false);
    }

    protected static string Display(string? value) =>
        string.IsNullOrWhiteSpace(value) ? "—" : value.Trim();

    protected static string FormatSigned(decimal value) =>
        value > 0m ? $"+{value:0.0000}" : value.ToString("0.0000");

    protected static decimal ClampPercentage(decimal value) =>
        Math.Clamp(value, 0m, 100m);

    protected static string ImpactLabel(decimal change)
    {
        var magnitude = Math.Abs(change);
        return magnitude switch
        {
            >= 0.10m => "High",
            >= 0.05m => "Medium",
            > 0m => "Low",
            _ => "None"
        };
    }

    private static string SuggestNextVersion(string baseVersion)
    {
        var parts = baseVersion.Split('.', StringSplitOptions.RemoveEmptyEntries);

        if (parts.Length >= 2 &&
            int.TryParse(parts[0], out var major) &&
            int.TryParse(parts[1], out var minor))
        {
            return $"{major}.{minor + 1}.0";
        }

        return $"{baseVersion}.1";
    }

    protected sealed class WeightEditorItem
    {
        public string FeatureCode { get; set; } = string.Empty;
        public string DisplayName { get; set; } = string.Empty;
        public decimal BaseWeight { get; set; }
        public decimal NewWeight { get; set; }
        public decimal Change => NewWeight - BaseWeight;
        public decimal Percentage => NewWeight * 100m;
    }

    protected sealed record WizardStep(
        int Number,
        string Title,
        string Subtitle);

    protected sealed record ValidationCheck(
        string Name,
        bool Passed,
        string Detail);
}
