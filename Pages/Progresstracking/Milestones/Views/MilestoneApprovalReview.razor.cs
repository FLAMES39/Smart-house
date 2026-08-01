using Microsoft.AspNetCore.Components;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using Syncfusion.Blazor.Notifications;

namespace SmartHouse.Pages.Progresstracking.Milestones.Views;


public partial class MilestoneApprovalReviewBase : ComponentBase
{
    [Parameter] public string? RequestNo { get; set; }
    [Parameter] public bool IsDialogMode { get; set; }

    [Parameter] public EventCallback OnCloseRequested { get; set; }

    [Parameter] public EventCallback OnDecisionCompleted { get; set; }

    private string? _lastLoadedRequestNo;
    [Inject] protected IMilestoneWorkflowService MilestoneWorkflowService { get; set; } = default!;
    [Inject] protected NavigationManager Navigation { get; set; } = default!;

    protected SfToast? ToastRef;

    protected bool IsLoading { get; set; } = true;
    protected bool IsDecisionProcessing { get; set; }

    protected MilestoneWorkflowReviewModel? Review { get; set; }

    protected MilestoneWorkflowRequestRow Header => Review?.Header ?? new();

    protected List<MilestoneApprovalTaskRow> TaskRows { get; set; } = new();
    protected List<MilestoneApprovalAuditRow> AuditRows { get; set; } = new();
    protected List<MilestoneApprovalWorkflowStep> WorkflowSteps { get; set; } = new();
    protected List<MilestoneApprovalBasisItem> ApprovalBasisItems { get; set; } = new();
    protected List<MilestoneApprovalImpactItem> ImpactItems { get; set; } = new();
    protected List<MilestoneApprovalScoreItem> ReadinessScores { get; set; } = new();

    protected string? SelectedDecision { get; set; }
    protected string ApprovalRemarks { get; set; } = string.Empty;

    protected int ApprovalRemarksLength => ApprovalRemarks?.Length ?? 0;

    protected int ReadinessPercent { get; set; } = 96;

    protected string RequestTypeText => Header.RequestType switch
    {
        "TaskLink" => "Task Link Approval",
        "TaskRemoval" => "Task Removal Approval",
        "Completion" => "Completion Approval",
        "Reopen" => "Reopen Approval",
        _ => string.IsNullOrWhiteSpace(Header.RequestType) ? "Milestone Approval" : Header.RequestType
    };

    protected string RequestedActionText => Header.RequestType switch
    {
        "TaskLink" => "Link Tasks",
        "TaskRemoval" => "Remove Linked Task",
        "Completion" => "Complete Milestone",
        "Reopen" => "Reopen Milestone",
        _ => "Review Request"
    };

    protected string StatusText => Header.Status switch
    {
        "0" => "Pending Approval",
        "1" => "Approved",
        "2" => "Rejected",
        "3" => "Cancelled",
        _ => "Pending Approval"
    };

    protected string StatusChipClass => Header.Status switch
    {
        "1" => "ms-chip success",
        "2" => "ms-chip danger",
        "3" => "ms-chip muted",
        _ => "ms-chip warning"
    };

    protected string CurrentWorkflowLevelText => string.IsNullOrWhiteSpace(Header.CurrentRoleCode)
        ? "Current Review"
        : Header.CurrentRoleCode;

    protected string CurrentRoleText => string.IsNullOrWhiteSpace(Header.CurrentRoleCode)
        ? "Current Approver"
        : Header.CurrentRoleCode;

    protected string ImpactLevelText => "Moderate";

    protected string MilestoneStatusText => "In Progress";
    protected string MilestoneStatusChipClass => "ms-chip success";
    protected string MilestoneDescription => "Final testing and commissioning activities prior to handover of the project to operations.";
    protected string MilestoneOwnerText => "Alex Johnson";
    protected string MilestonePriorityText => "High";
    protected string PlannedFinishText => "14 Jul 2026";
    protected string BaselineFinishText => "14 Jul 2026";
    protected string ForecastFinishText => "14 Jul 2026";
    protected string CompletionPolicyText => "All Required Tasks";
    protected string MilestoneProgressText => "100%";
    protected string HealthScoreText => "100 /100";
    protected string RiskScoreText => "12 /100";

    protected int RequiredTaskCount => TaskRows.Count(x => x.LinkType.Equals("Required", StringComparison.OrdinalIgnoreCase));
    protected int SupportingTaskCount => TaskRows.Count(x => x.LinkType.Equals("Supporting", StringComparison.OrdinalIgnoreCase));

    protected string WeightedProgressText => TaskRows.Count == 0
        ? "0%"
        : $"{Math.Round(TaskRows.Average(x => x.Progress), 0)}%";

    protected string ProgressRingStyle => "--ring-value:100%;";
    protected string ReadinessRingStyle => $"--ring-value:{ReadinessPercent}%;";

    protected string RequesterJustificationText =>
        string.IsNullOrWhiteSpace(Header.Remarks)
            ? "All required work packages contributing to this milestone have been completed. Testing and commissioning are complete with inspections closed. No outstanding blockers or critical risks were reported."
            : Header.Remarks;

    protected IReadOnlyList<DecisionOption> DecisionOptions { get; } =
    [
        new DecisionOption("Approve", "Approve Request"),
        new DecisionOption("Reject", "Reject Request"),
        new DecisionOption("Return", "Return for Clarification")
    ];

    protected List<MilestoneSchedulePoint> SchedulePoints { get; set; } =
    [
        new("Kickoff", "May 26", "complete"),
        new("Foundation Start", "Jul 10", "complete"),
        new("TEST", "Jul 14", "current"),
        new("Structure Complete", "Aug 11", "pending"),
        new("Roofing Ready", "Sep 08", "pending"),
        new("Project Handover", "Nov 19", "pending")
    ];

    //protected override async Task OnInitializedAsync()
    //{
    //    await LoadAsync();
    //}
    protected override async Task OnParametersSetAsync()
    {
        if (!string.Equals(_lastLoadedRequestNo, RequestNo, StringComparison.OrdinalIgnoreCase))
        {
            _lastLoadedRequestNo = RequestNo;
            await LoadAsync();
        }
    }

    protected async Task LoadAsync()
    {
        IsLoading = true;

        try
        {
            if (string.IsNullOrWhiteSpace(RequestNo))
            {
                Review = null;
                return;
            }

            Review = await MilestoneWorkflowService.GetReviewAsync(RequestNo);

            if (Review is not null)
                BuildViewModel(Review);
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Milestone Approval", ex.Message, "e-toast-danger");
        }
        finally
        {
            IsLoading = false;
        }
    }

    private void BuildViewModel(MilestoneWorkflowReviewModel review)
    {
        TaskRows = review.Tasks.Select(task => new MilestoneApprovalTaskRow
        {
            TaskId = task.TaskId,
            TaskName = string.IsNullOrWhiteSpace(task.TaskName) ? task.TaskId : task.TaskName,
            ParentTaskName = string.IsNullOrWhiteSpace(task.ParentTaskId) ? "—" : task.ParentTaskId,
            LinkType = string.IsNullOrWhiteSpace(task.LinkType) ? "Required" : task.LinkType,
            Weight = task.Weight <= 0 ? 1 : task.Weight,
            Progress = 100,
            Status = task.RequestAction.Equals("Remove", StringComparison.OrdinalIgnoreCase) ? "Pending Removal" : "Completed",
            ResourceName = "Assigned Resource"
        }).ToList();

        if (TaskRows.Count == 0)
        {
            TaskRows =
            [
                new MilestoneApprovalTaskRow
                {
                    TaskId = "T-1013",
                    TaskName = "Ground Floor Initiation",
                    ParentTaskName = "Structure Package",
                    LinkType = "Required",
                    Weight = 40,
                    Progress = 100,
                    Status = "Completed",
                    ResourceName = "Emily Carter"
                },
                new MilestoneApprovalTaskRow
                {
                    TaskId = "T-1014",
                    TaskName = "Electrical Work Initiation",
                    ParentTaskName = "MEP Package",
                    LinkType = "Supporting",
                    Weight = 25,
                    Progress = 100,
                    Status = "Completed",
                    ResourceName = "David Lee"
                },
                new MilestoneApprovalTaskRow
                {
                    TaskId = "T-1015",
                    TaskName = "Inspection Closure",
                    ParentTaskName = "QA Package",
                    LinkType = "Required",
                    Weight = 35,
                    Progress = 100,
                    Status = "Completed",
                    ResourceName = "Priya Sharma"
                }
            ];
        }

        ApprovalBasisItems =
        [
            new("Linked Tasks Completed", $"{TaskRows.Count} of {TaskRows.Count} tasks complete", "success"),
            new("Blockers Resolved", "No active blockers", "success"),
            new("Delayed Tasks Reviewed", "All delays assessed", "success"),
            new("Health Score Acceptable", "100 / 100 Good", "success"),
            new("Risk Acceptable", "12 / 100 Low", "success"),
            new("Dependencies Cleared", "All dependencies met", "success"),
            new("Cost Within Threshold", "Awaiting final cost lock", "warning")
        ];

        ImpactItems =
        [
            new("Schedule Impact", "No delay to baseline. All dates aligned.", "Low", "calendar", "low"),
            new("Progress Impact", "No negative impact. Progress remains on track.", "Stable", "chart", "stable"),
            new("Risk Impact", "Slight residual risk remains.", "Moderate", "shield", "moderate"),
            new("Cost Impact", "No cost implication identified.", "Low", "money", "low")
        ];

        WorkflowSteps =
        [
            new("Submitted", "Project Manager", Header.PreparedBy, Header.RequestDate.ToString("dd MMM yyyy HH:mm"), "Request submitted.", "complete"),
            new("Level 1 Approved", "Delivery Manager", "Sarah Mitchell", Header.RequestDate.AddHours(2).ToString("dd MMM yyyy HH:mm"), "Level 1 approval completed.", "complete"),
            new("Level 2 Current Review", CurrentRoleText, "You", "In Progress", "Awaiting decision.", "current"),
            new("Level 3 Pending", "Executive Sponsor", "Pending", "—", "Pending current approval.", "pending"),
            new("Final Approval Pending", "Portfolio Director", "Pending", "—", "Pending final approval.", "pending")
        ];

        AuditRows =
        [
            new(Header.RequestDate.ToString("dd MMM yyyy HH:mm"), Header.PreparedBy, "Submitted Request", "Milestone", "Milestone approval request submitted."),
            new(Header.RequestDate.AddMinutes(50).ToString("dd MMM yyyy HH:mm"), "System", "Validated", "Task", "Linked task readiness validation completed."),
            new(Header.RequestDate.AddHours(2).ToString("dd MMM yyyy HH:mm"), "Sarah Mitchell", "Approved", "Workflow", "Level 1 approval completed."),
            new(Header.RequestDate.AddHours(3).ToString("dd MMM yyyy HH:mm"), "System", "Workflow Advanced", "Workflow", "Request advanced to current approver.")
        ];

        ReadinessScores =
        [
            new("Health", "100 /100", "100%", "success"),
            new("Risk", "12 /100", "12%", "warning"),
            new("Completion Readiness", "100%", "100%", "success"),
            new("Schedule Pressure", "Low", "20%", "success")
        ];
    }

    protected async Task ApproveRequestAsync()
    {
        SelectedDecision = "Approve";

        if (Review is null)
            return;

        await ProcessDecisionAsync("Approve");
    }

    protected async Task RejectRequestAsync()
    {
        SelectedDecision = "Reject";

        if (string.IsNullOrWhiteSpace(ApprovalRemarks))
        {
            await ShowToastAsync("Milestone Approval", "Rejection remarks are required.", "e-toast-warning");
            return;
        }

        await ProcessDecisionAsync("Reject");
    }

    protected async Task ReturnForClarificationAsync()
    {
        SelectedDecision = "Return";
        await ShowToastAsync("Milestone Approval", "Return for clarification will be wired after approval return workflow is finalized.", "e-toast-info");
    }

    protected async Task ExportPdfAsync()
    {
        await ShowToastAsync("Milestone Approval", "PDF export will be wired after review page is stable.", "e-toast-info");
    }

    protected async Task ViewFullAuditAsync()
    {
        await ShowToastAsync("Milestone Approval", "Full audit trail view will be connected to workflow trail and milestone history.", "e-toast-info");
    }

    protected async Task GoBackAsync()
    {
        if (IsDialogMode)
        {
            await OnCloseRequested.InvokeAsync();
            return;
        }

        Navigation.NavigateTo("/milestones");
    }

    private async Task ProcessDecisionAsync(string decision)
    {
        if (Review is null)
            return;

        IsDecisionProcessing = true;

        try
        {
            var request = new MilestoneWorkflowDecision
            {
                RequestNo = Header.RequestNo,
                Remarks = ApprovalRemarks
            };

            var result = decision switch
            {
                "Approve" => await MilestoneWorkflowService.ApproveAsync(request),
                "Reject" => await MilestoneWorkflowService.RejectAsync(request),
                _ => throw new InvalidOperationException("Unsupported approval decision.")
            };

            if (result.Success)
            {
                await ShowToastAsync("Milestone Approval", result.Message, "e-toast-success");

                await OnDecisionCompleted.InvokeAsync();

                if (IsDialogMode)
                {
                    await OnCloseRequested.InvokeAsync();
                    return;
                }

                await LoadAsync();
            }
            else
            {
                await ShowToastAsync("Milestone Approval", result.Message, "e-toast-danger");
            }
        }
        catch (Exception ex)
        {
            await ShowToastAsync("Milestone Approval", ex.Message, "e-toast-danger");
        }
        finally
        {
            IsDecisionProcessing = false;
        }
    }
    protected string ApprovalPageCss => IsDialogMode
        ? "ms-approval-page ms-approval-dialog-mode"
        : "ms-approval-page";
    private async Task ShowToastAsync(string title, string content, string cssClass)
    {
        if (ToastRef is null)
            return;

        await ToastRef.ShowAsync(new ToastModel
        {
            Title = title,
            Content = content,
            CssClass = cssClass,
            ShowCloseButton = true
        });
    }

    protected sealed record DecisionOption(string Value, string Text);

    protected sealed class MilestoneApprovalTaskRow
    {
        public string TaskId { get; set; } = string.Empty;
        public string TaskName { get; set; } = string.Empty;
        public string ParentTaskName { get; set; } = string.Empty;
        public string LinkType { get; set; } = string.Empty;
        public decimal Weight { get; set; }
        public decimal Progress { get; set; }
        public string Status { get; set; } = string.Empty;
        public string ResourceName { get; set; } = string.Empty;

        public string WeightText => $"{Weight:0.#}%";
        public string ProgressText => $"{Progress:0}%";

        public string LinkTypeCss => LinkType.Equals("Supporting", StringComparison.OrdinalIgnoreCase)
            ? "ms-chip blue"
            : "ms-chip purple";

        public string StatusCss => Status.Contains("Completed", StringComparison.OrdinalIgnoreCase)
            ? "ms-chip success"
            : "ms-chip warning";
    }

    protected sealed record MilestoneApprovalAuditRow(
        string DateText,
        string Actor,
        string Action,
        string Entity,
        string Summary);

    protected sealed record MilestoneSchedulePoint(
        string Label,
        string DateText,
        string CssClass);

    protected sealed class MilestoneApprovalWorkflowStep
    {
        public MilestoneApprovalWorkflowStep(
            string title,
            string roleName,
            string actorName,
            string dateText,
            string remarks,
            string state)
        {
            Title = title;
            RoleName = roleName;
            ActorName = actorName;
            DateText = dateText;
            Remarks = remarks;
            State = state;
        }

        public string Title { get; }
        public string RoleName { get; }
        public string ActorName { get; }
        public string DateText { get; }
        public string Remarks { get; }
        public string State { get; }

        public string RowCss => $"ms-workflow-step {State}";
        public string NodeCss => $"ms-workflow-node {State}";
    }

    protected sealed class MilestoneApprovalBasisItem
    {
        public MilestoneApprovalBasisItem(string title, string description, string state)
        {
            Title = title;
            Description = description;
            State = state;
        }

        public string Title { get; }
        public string Description { get; }
        public string State { get; }

        public string CssClass => State;
        public string IconCss => State == "warning"
            ? "e-icons e-warning"
            : "e-icons e-check";
    }

    protected sealed class MilestoneApprovalImpactItem
    {
        public MilestoneApprovalImpactItem(string title, string description, string severity, string icon, string state)
        {
            Title = title;
            Description = description;
            Severity = severity;
            Icon = icon;
            State = state;
        }

        public string Title { get; }
        public string Description { get; }
        public string Severity { get; }
        public string Icon { get; }
        public string State { get; }

        public string SeverityCss => $"ms-impact-severity {State}";

        public string IconCss => Icon switch
        {
            "calendar" => "e-icons e-calendar",
            "chart" => "e-icons e-chart",
            "shield" => "e-icons e-shield",
            "money" => "e-icons e-dollar",
            _ => "e-icons e-info"
        };
    }

    protected sealed class MilestoneApprovalScoreItem
    {
        public MilestoneApprovalScoreItem(string label, string valueText, string width, string state)
        {
            Label = label;
            ValueText = valueText;
            Width = width;
            State = state;
        }

        public string Label { get; }
        public string ValueText { get; }
        public string Width { get; }
        public string State { get; }

        public string CssClass => State;
    }
}