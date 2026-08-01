using Microsoft.AspNetCore.Components;
using Microsoft.JSInterop;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using SmartHouse.Pages.Progresstracking.Milestones.Models;
using Syncfusion.Blazor.Calendars;
using Syncfusion.Blazor.Inputs;
using Syncfusion.Blazor.Notifications;
using Syncfusion.Pdf;
using Syncfusion.Pdf.Graphics;
using Syncfusion.Pdf.Grid;
using Syncfusion.Drawing;
using System.Globalization;
using System.Text;
using static SmartHouse.Pages.Progresstracking.Milestones.Constants.MilestoneConstants;

namespace SmartHouse.Pages.Progresstracking.Milestones.Views;

public partial class Milestone
{
    [Inject] private IMilestoneService MilestoneService { get; set; } = default!;
    [Inject] private IMilestoneWorkflowService MilestoneWorkflowService { get; set; } = default!;
    [Inject] private Tasktimestamprepository TaskTimestampRepository { get; set; } = default!;
    [Inject] private IJSRuntime JS { get; set; } = default!;
    private SfToast? ToastObj;
    private MilestoneControlCenterModel _model = new();

    private bool _isLoading = true;
    private bool _isBusy;

    private string _activeTab = MilestoneTabKeys.Overview;
    private string _milestoneSearchText = string.Empty;
    private string _availableTaskSearchText = string.Empty;

    private bool _showMilestoneDialog;
    private bool _showLinkTasksDialog;
    private bool _showCompleteDialog;
    private bool _showRemoveTaskDialog;
    protected string ProjectFilter { get; set; } = "All";
    protected DateTime? SubmittedDateFilter { get; set; }
    private MilestoneFormModel _milestoneForm = new();

    private List<AvailableTaskLinkRow> _availableTasks = new();
    private List<AvailableTaskLinkRow> _linkDrafts = new();
    private List<MilestoneProgressHistoryRow> _progressHistory = new();

    private string? _removeTaskId;
    private string _removeTaskName = string.Empty;
    private string _removeTaskReason = string.Empty;

    private bool _completeAcknowledged;
    private bool _forceCompleteWithJustification;
    private string _completeConfirmationText = string.Empty;
    private string? _completionRemarks;
    private bool _canOpenMilestoneApprovals;
    private bool _isApprovalAccessLoading;
    private bool _showMilestoneApprovalsDialog;

    private List<MilestoneWorkflowRequestRow> _pendingMilestoneApprovalRows = new();
    private readonly List<MilestoneTabItem> _tabs =
    [
        new(MilestoneTabKeys.Overview, "Overview"),
        new(MilestoneTabKeys.DeliveryTimeline, "Delivery Timeline"),
        new(MilestoneTabKeys.TaskBreakdown, "Task Breakdown"),
        new(MilestoneTabKeys.LinkedTasks, "Linked Tasks"),
        new(MilestoneTabKeys.ProgressHistory, "Progress History"),
        new(MilestoneTabKeys.AuditTrail, "Audit Trail")
    ];

    private static readonly List<string> PriorityOptions =
    [
        MilestonePriorities.Low,
        MilestonePriorities.Medium,
        MilestonePriorities.High,
        MilestonePriorities.Critical
    ];

    private static readonly List<string> StatusOptions =
    [
        MilestoneStatuses.NotStarted,
        MilestoneStatuses.InProgress,
        MilestoneStatuses.AtRisk,
        MilestoneStatuses.Delayed,
        MilestoneStatuses.Completed,
        MilestoneStatuses.Reopened,
        MilestoneStatuses.Cancelled
    ];

    private static readonly List<string> LinkTypeOptions =
    [
        MilestoneTaskLinkTypes.Required,
        MilestoneTaskLinkTypes.Supporting,
        MilestoneTaskLinkTypes.Optional
    ];

    private static readonly List<CompletionPolicyOption> CompletionPolicyOptions =
    [
        new("Require linked tasks complete", MilestoneCompletionPolicies.RequireLinkedTasksComplete),
        new("Allow completion with justification", MilestoneCompletionPolicies.AllowWithJustification)
    ];

    private ProjectMilestoneModel? SelectedMilestone => _model.SelectedMilestone;

    private string DashboardProjectLabel =>
        string.IsNullOrWhiteSpace(_model.Dashboard.ProjectName)
            ? "Selected project"
            : _model.Dashboard.ProjectName;
    private async Task LoadMilestoneApprovalAccessAsync()
    {
        try
        {
            _isApprovalAccessLoading = true;

            var access = await MilestoneWorkflowService.GetCurrentApprovalAccessAsync();

            _canOpenMilestoneApprovals = access.CanApprove;
            _pendingMilestoneApprovalRows = access.PendingRequests
                .OrderByDescending(x => x.RequestDate)
                .ThenByDescending(x => x.AutoNumber)
                .ToList();
        }
        catch
        {
            _canOpenMilestoneApprovals = false;
            _pendingMilestoneApprovalRows.Clear();
        }
        finally
        {
            _isApprovalAccessLoading = false;
        }
    }

    private IEnumerable<ProjectMilestoneModel> FilteredMilestones
    {
        get
        {
            if (string.IsNullOrWhiteSpace(_milestoneSearchText))
                return _model.Milestones;

            return _model.Milestones.Where(item =>
                Contains(item.MilestoneCode, _milestoneSearchText) ||
                Contains(item.MilestoneName, _milestoneSearchText) ||
                Contains(item.Status, _milestoneSearchText) ||
                Contains(item.Priority, _milestoneSearchText));
        }
    }

    private IEnumerable<AvailableTaskLinkRow> FilteredAvailableTasks
    {
        get
        {
            var query = _availableTasks
                .Where(item => !_linkDrafts.Any(draft => draft.TaskId.Equals(item.TaskId, StringComparison.OrdinalIgnoreCase)));

            if (string.IsNullOrWhiteSpace(_availableTaskSearchText))
                return query;

            return query.Where(item =>
                Contains(item.TaskId, _availableTaskSearchText) ||
                Contains(item.TaskName, _availableTaskSearchText) ||
                Contains(item.Status, _availableTaskSearchText) ||
                Contains(item.ResourceName, _availableTaskSearchText));
        }
    }

    private int InProgressTaskCount =>
        _model.SelectedMilestoneTasks.Count(item =>
            item.Status.Equals(MilestoneStatuses.InProgress, StringComparison.OrdinalIgnoreCase) &&
            !item.IsCompleted);

    private int NotStartedTaskCount =>
        _model.SelectedMilestoneTasks.Count(item =>
            item.Status.Equals(MilestoneStatuses.NotStarted, StringComparison.OrdinalIgnoreCase) ||
            item.Progress <= 0);

    private bool CanForceCompleteWithJustification =>
        SelectedMilestone is not null &&
        (SelectedMilestone.DelayedTaskCount > 0 ||
         SelectedMilestone.BlockedTaskCount > 0 ||
         _model.SelectedMilestoneTasks.Any(item => !item.IsCompleted));

    protected override async Task OnInitializedAsync()
    {
        await LoadCommandCenterAsync();
    }

    private async Task LoadCommandCenterAsync(string? selectedMilestoneCode = null)
    {
        try
        {
            _isLoading = true;

            _model = await MilestoneService.GetControlCenterAsync(selectedMilestoneCode);

            await LoadProgressHistoryAsync();

            await LoadMilestoneApprovalAccessAsync();
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isLoading = false;
        }
    }
    //private async Task OpenMilestoneApprovalsDialogAsync()
    //{
    //    await LoadMilestoneApprovalAccessAsync();

    //    _approvalSearchText = string.Empty;
    //    _showMilestoneApprovalsDialog = true;
    //}

    //private bool _showMilestoneApprovalsDialog;
    private async Task OpenMilestoneApprovalsDialogAsync()
    {
        if (_isBusy || _isApprovalAccessLoading)
            return;

        await LoadMilestoneApprovalAccessAsync();

        _showMilestoneApprovalsDialog = true;
    }

    private async Task OnMilestoneApprovalDecisionCompletedAsync()
    {
        await LoadCommandCenterAsync(SelectedMilestone?.MilestoneCode);
    }
    private Task OnMilestoneApprovalClosedAsync()
    {
        return Task.CompletedTask;
    }

    private async Task SelectMilestoneAsync(string milestoneCode)
    {
        if (string.IsNullOrWhiteSpace(milestoneCode))
            return;

        _activeTab = MilestoneTabKeys.Overview;

        await LoadCommandCenterAsync(milestoneCode);
    }

    private void SetActiveTab(string tabKey)
    {
        if (string.IsNullOrWhiteSpace(tabKey))
            return;

        _activeTab = tabKey;
    }

    private async Task RefreshHealthAsync()
    {
        if (SelectedMilestone is null || _isBusy)
            return;

        try
        {
            _isBusy = true;

            var result = await MilestoneService.RefreshMilestoneHealthAsync(
                SelectedMilestone.ProjectId,
                SelectedMilestone.MilestoneCode);

            if (!result.Success)
            {
                await ShowAlertAsync(result.Message);
                return;
            }

            await ShowSuccessAsync(result.Message);

            await LoadCommandCenterAsync(SelectedMilestone.MilestoneCode);
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isBusy = false;
        }
    }
    private void OpenCreateMilestoneDialog()
    {
        _milestoneForm = new MilestoneFormModel
        {
            IsEditMode = false,
            Status = MilestoneStatuses.NotStarted,
            Priority = MilestonePriorities.Medium,
            CompletionPolicy = MilestoneCompletionPolicies.RequireLinkedTasksComplete
        };

        _showMilestoneDialog = true;
    }

    private void OpenEditMilestoneDialog()
    {
        if (SelectedMilestone is null)
            return;

        _milestoneForm = new MilestoneFormModel
        {
            IsEditMode = true,
            ProjectId = SelectedMilestone.ProjectId,
            MilestoneCode = SelectedMilestone.MilestoneCode,
            MilestoneName = SelectedMilestone.MilestoneName,
            Description = SelectedMilestone.Description,
            PlannedStartDate = SelectedMilestone.PlannedStartDate,
            PlannedFinishDate = SelectedMilestone.PlannedFinishDate,
            BaselineFinishDate = SelectedMilestone.BaselineFinishDate,
            Priority = SelectedMilestone.Priority,
            Status = SelectedMilestone.Status,
            OwnerResourceId = SelectedMilestone.OwnerResourceId,
            CompletionPolicy = SelectedMilestone.CompletionPolicy
        };

        _showMilestoneDialog = true;
    }

    private void CloseMilestoneDialog()
    {
        _showMilestoneDialog = false;
    }

    private async Task SaveMilestoneAsync()
    {
        if (_isBusy)
            return;

        try
        {
            _isBusy = true;

            if (string.IsNullOrWhiteSpace(_milestoneForm.MilestoneName))
            {
                await ShowAlertAsync("Milestone name is required.");
                return;
            }

            if (_milestoneForm.PlannedStartDate.HasValue &&
                _milestoneForm.PlannedFinishDate.HasValue &&
                _milestoneForm.PlannedStartDate.Value.Date > _milestoneForm.PlannedFinishDate.Value.Date)
            {
                await ShowAlertAsync("Planned start date cannot be later than planned finish date.");
                return;
            }

            MilestoneOperationResult result;

            if (_milestoneForm.IsEditMode)
            {
                result = await MilestoneService.UpdateMilestoneAsync(new UpdateMilestoneRequest
                {
                    ProjectId = _milestoneForm.ProjectId,
                    MilestoneCode = _milestoneForm.MilestoneCode,
                    MilestoneName = _milestoneForm.MilestoneName,
                    Description = _milestoneForm.Description,
                    PlannedStartDate = _milestoneForm.PlannedStartDate,
                    PlannedFinishDate = _milestoneForm.PlannedFinishDate,
                    BaselineFinishDate = _milestoneForm.BaselineFinishDate,
                    Priority = _milestoneForm.Priority,
                    Status = _milestoneForm.Status,
                    OwnerResourceId = _milestoneForm.OwnerResourceId,
                    CompletionPolicy = _milestoneForm.CompletionPolicy
                });
            }
            else
            {
                result = await MilestoneService.CreateMilestoneAsync(new CreateMilestoneRequest
                {
                    MilestoneName = _milestoneForm.MilestoneName,
                    Description = _milestoneForm.Description,
                    PlannedStartDate = _milestoneForm.PlannedStartDate,
                    PlannedFinishDate = _milestoneForm.PlannedFinishDate,
                    BaselineFinishDate = _milestoneForm.BaselineFinishDate,
                    Priority = _milestoneForm.Priority,
                    OwnerResourceId = _milestoneForm.OwnerResourceId,
                    CompletionPolicy = _milestoneForm.CompletionPolicy
                });
            }

            if (!result.Success)
            {
                await ShowAlertAsync(result.Message);
                return;
            }

            await ShowSuccessAsync(result.Message);

            _showMilestoneDialog = false;

            await LoadCommandCenterAsync(result.MilestoneCode ?? SelectedMilestone?.MilestoneCode);
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isBusy = false;
        }
    }
    private async Task OpenLinkTasksDialog()
    {
        if (SelectedMilestone is null)
            return;

        _availableTaskSearchText = string.Empty;
        _linkDrafts.Clear();

        await LoadAvailableTasksAsync();

        _showLinkTasksDialog = true;
    }

    private void CloseLinkTasksDialog()
    {
        _showLinkTasksDialog = false;
        _availableTasks.Clear();
        _linkDrafts.Clear();
    }

    private async Task LoadAvailableTasksAsync()
    {
        if (SelectedMilestone is null)
            return;

        var rows = await MilestoneService.GetAvailableTasksForMilestoneAsync(
            SelectedMilestone.ProjectId,
            SelectedMilestone.MilestoneCode);

        _availableTasks = rows
            .Select(item => new AvailableTaskLinkRow
            {
                TaskId = item.TaskId,
                ParentTaskId = item.ParentTaskId,
                TaskName = item.TaskName,
                Status = item.Status,
                Progress = item.Progress,
                ProjectProgress = 0,
                Work = item.Work,
                StartDate = item.StartDate,
                EndDate = item.EndDate,
                ResourceId = item.ResourceId,
                ResourceName = item.ResourceName,
                LinkType = MilestoneTaskLinkTypes.Required,
                Weight = 1.00m,
                ContributesProgress = true
            })
            .OrderBy(item => item.EndDate)
            .ThenBy(item => item.TaskName)
            .ToList();
    }
    private void AddSelectedAvailableTasksToDraft()
    {
        var selectedRows = _availableTasks
            .Where(item => item.IsSelected)
            .ToList();

        foreach (var row in selectedRows)
        {
            if (_linkDrafts.Any(item => item.TaskId.Equals(row.TaskId, StringComparison.OrdinalIgnoreCase)))
                continue;

            row.IsSelected = false;

            _linkDrafts.Add(new AvailableTaskLinkRow
            {
                TaskId = row.TaskId,
                ParentTaskId = row.ParentTaskId,
                TaskName = row.TaskName,
                Status = row.Status,
                Progress = row.Progress,
                ProjectProgress = row.ProjectProgress,
                Work = row.Work,
                StartDate = row.StartDate,
                EndDate = row.EndDate,
                ResourceId = row.ResourceId,
                ResourceName = row.ResourceName,
                LinkType = row.LinkType,
                Weight = row.Weight,
                ContributesProgress = row.ContributesProgress
            });
        }
    }

    private void RemoveLinkDraft(string taskId)
    {
        _linkDrafts.RemoveAll(item =>
            item.TaskId.Equals(taskId, StringComparison.OrdinalIgnoreCase));
    }

    private void ClearLinkDrafts()
    {
        _linkDrafts.Clear();
    }

    private async Task LinkSelectedTasksAsync()
    {
        if (SelectedMilestone is null || _isBusy)
            return;

        if (!_linkDrafts.Any())
        {
            await ShowAlertAsync("Select at least one task to link.");
            return;
        }

        try
        {
            _isBusy = true;

            var result = await MilestoneWorkflowService.SubmitTaskLinkRequestAsync(
                new SubmitMilestoneTaskLinkWorkflowRequest
                {
                    ProjectId = SelectedMilestone.ProjectId,
                    MilestoneCode = SelectedMilestone.MilestoneCode,
                    Remarks = "Task link request submitted from milestone command center.",
                    Tasks = _linkDrafts.Select(task => new LinkMilestoneTaskRequest
                    {
                        ProjectId = SelectedMilestone.ProjectId,
                        MilestoneCode = SelectedMilestone.MilestoneCode,
                        TaskId = task.TaskId,
                        ParentTaskId = task.ParentTaskId,
                        LinkType = task.LinkType,
                        Weight = task.Weight,
                        ContributesProgress = task.ContributesProgress
                    }).ToList()
                });

            if (!result.Success)
            {
                await ShowAlertAsync(result.Message);
                return;
            }

            await ShowSuccessAsync(result.Message);

            _showLinkTasksDialog = false;
            _availableTasks.Clear();
            _linkDrafts.Clear();

            await LoadCommandCenterAsync(SelectedMilestone.MilestoneCode);
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isBusy = false;
        }
    }
    private void OpenRemoveTaskDialog(MilestoneTaskModel? task)
    {
        if (task is null)
            return;

        _removeTaskId = task.TaskId;
        _removeTaskName = $"{task.TaskId} - {task.TaskName}";
        _removeTaskReason = string.Empty;

        _showRemoveTaskDialog = true;
    }

    private void CloseRemoveTaskDialog()
    {
        _showRemoveTaskDialog = false;
        _removeTaskId = null;
        _removeTaskName = string.Empty;
        _removeTaskReason = string.Empty;
    }

    private async Task RemoveLinkedTaskAsync()
    {
        if (SelectedMilestone is null || string.IsNullOrWhiteSpace(_removeTaskId) || _isBusy)
            return;

        if (string.IsNullOrWhiteSpace(_removeTaskReason))
        {
            await ShowAlertAsync("Removal reason is required.");
            return;
        }

        try
        {
            _isBusy = true;

            var result = await MilestoneWorkflowService.SubmitTaskRemovalRequestAsync(
                new SubmitMilestoneTaskRemovalWorkflowRequest
                {
                    ProjectId = SelectedMilestone.ProjectId,
                    MilestoneCode = SelectedMilestone.MilestoneCode,
                    TaskId = _removeTaskId,
                    RemovalReason = _removeTaskReason
                });

            if (!result.Success)
            {
                await ShowAlertAsync(result.Message);
                return;
            }

            await ShowSuccessAsync(result.Message);

            CloseRemoveTaskDialog();

            await LoadCommandCenterAsync(SelectedMilestone.MilestoneCode);
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isBusy = false;
        }
    }
    private void OpenCompleteMilestoneDialog()
    {
        if (SelectedMilestone is null)
            return;

        _completeAcknowledged = false;
        _forceCompleteWithJustification = false;
        _completeConfirmationText = string.Empty;
        _completionRemarks = string.Empty;

        _showCompleteDialog = true;
    }

    private void CloseCompleteDialog()
    {
        _showCompleteDialog = false;
    }

    private async Task CompleteMilestoneAsync()
    {
        if (SelectedMilestone is null || _isBusy)
            return;

        if (!_completeAcknowledged)
        {
            await ShowAlertAsync("Please acknowledge that this action will close the milestone.");
            return;
        }

        if (!_completeConfirmationText.Equals("COMPLETE", StringComparison.OrdinalIgnoreCase))
        {
            await ShowAlertAsync("Type COMPLETE to confirm milestone closure.");
            return;
        }

        if (CanForceCompleteWithJustification &&
            _forceCompleteWithJustification &&
            string.IsNullOrWhiteSpace(_completionRemarks))
        {
            await ShowAlertAsync("Remarks are required when completing with justification.");
            return;
        }

        try
        {
            _isBusy = true;

            var result = await MilestoneWorkflowService.SubmitCompletionRequestAsync(
                new SubmitMilestoneCompletionWorkflowRequest
                {
                    ProjectId = SelectedMilestone.ProjectId,
                    MilestoneCode = SelectedMilestone.MilestoneCode,
                    CompletionRemarks = _completionRemarks,
                    ForceCompleteWithJustification = _forceCompleteWithJustification
                });

            if (!result.Success)
            {
                await ShowAlertAsync(result.Message);
                return;
            }

            await ShowSuccessAsync(result.Message);

            _showCompleteDialog = false;

            await LoadCommandCenterAsync(SelectedMilestone.MilestoneCode);
        }
        catch (Exception ex)
        {
            await ShowAlertAsync(ex.Message);
        }
        finally
        {
            _isBusy = false;
        }
    }

    private async Task LoadProgressHistoryAsync()
    {
        _progressHistory.Clear();

        if (SelectedMilestone is null || !_model.SelectedMilestoneTasks.Any())
            return;

        var linkedTaskIds = _model.SelectedMilestoneTasks
            .Select(item => item.TaskId)
            .ToHashSet(StringComparer.OrdinalIgnoreCase);

        var rows = await TaskTimestampRepository.GetTasksAsync();

        _progressHistory = rows
            .Where(item => Convert.ToString(item.ProjectId, CultureInfo.InvariantCulture) == SelectedMilestone.ProjectId)
            .Where(item => linkedTaskIds.Contains(Convert.ToString(item.TaskId, CultureInfo.InvariantCulture) ?? string.Empty))
            .Select(item => new MilestoneProgressHistoryRow
            {
                TaskId = Convert.ToString(item.TaskId, CultureInfo.InvariantCulture) ?? string.Empty,
                TaskName = item.Name ?? string.Empty,
                Status = item.Status ?? string.Empty,
                Progress = Convert.ToDecimal(item.Progress),
                ProjectProgress = Convert.ToDecimal(item.ProjectProgress),
                Work = Convert.ToDecimal(item.Work),
                Timestamp = item.Timestamp,
                ResourceName = item.ResourceName
            })
            .OrderByDescending(item => item.Timestamp)
            .ToList();
    }

    private async Task ExportCurrentMilestoneAsync()
    {
        if (SelectedMilestone is null)
        {
            await ShowAlertAsync("Select a milestone before exporting.");
            return;
        }

        var builder = new StringBuilder();

        builder.AppendLine("Milestone Code,Milestone Name,Status,Priority,Progress,Risk Score,Health Score,Linked Tasks,Completed Tasks,Delayed Tasks");
        builder.AppendLine($"{EscapeCsv(SelectedMilestone.MilestoneCode)},{EscapeCsv(SelectedMilestone.MilestoneName)},{EscapeCsv(SelectedMilestone.Status)},{EscapeCsv(SelectedMilestone.Priority)},{SelectedMilestone.Progress},{SelectedMilestone.RiskScore},{SelectedMilestone.HealthScore},{SelectedMilestone.LinkedTaskCount},{SelectedMilestone.CompletedTaskCount},{SelectedMilestone.DelayedTaskCount}");
        builder.AppendLine();
        builder.AppendLine("Task ID,Task Name,Status,Progress,Owner,Start,Finish,Work Hours,Cost");

        foreach (var task in _model.SelectedMilestoneTasks)
        {
            builder.AppendLine($"{EscapeCsv(task.TaskId)},{EscapeCsv(task.TaskName)},{EscapeCsv(task.Status)},{task.Progress},{EscapeCsv(task.ResourceName)},{FormatDate(task.BaselineStartDate)},{FormatDate(task.BaselineEndDate)},{task.BaselineWorkHours},{task.BaselineCost}");
        }

        var base64 = Convert.ToBase64String(Encoding.UTF8.GetBytes(builder.ToString()));
        var filename = $"{SelectedMilestone.MilestoneCode}-milestone-export.csv";

        await JS.InvokeVoidAsync(
            "smartHouseMilestoneDownload.downloadBase64File",
            filename,
            "text/csv",
            base64);
    }

    private void OnMilestoneSearchChanged(InputEventArgs args)
    {
        _milestoneSearchText = args.Value?.ToString() ?? string.Empty;
    }

    private void OnAvailableTaskSearchChanged(InputEventArgs args)
    {
        _availableTaskSearchText = args.Value?.ToString() ?? string.Empty;
    }

    private void ClearMilestoneSearch()
    {
        _milestoneSearchText = string.Empty;
    }

    private void ClearAvailableTaskSearch()
    {
        _availableTaskSearchText = string.Empty;
    }

    private List<TimelineNode> BuildTimelineNodes()
    {
        if (SelectedMilestone is null)
            return [];

        return
        [
            new TimelineNode("PS", "Planned Start", FormatDate(SelectedMilestone.PlannedStartDate), "The planned start date for milestone delivery.", SelectedMilestone.Progress > 0),
            new TimelineNode("PF", "Planned Finish", FormatDate(SelectedMilestone.PlannedFinishDate), "The expected planned completion date.", SelectedMilestone.Progress >= 100),
            new TimelineNode("BF", "Baseline Finish", FormatDate(SelectedMilestone.BaselineFinishDate), "Original baseline finish target.", SelectedMilestone.ActualFinishDate.HasValue),
            new TimelineNode("AF", "Actual Finish", FormatDate(SelectedMilestone.ActualFinishDate), "Final milestone closure date.", SelectedMilestone.IsCompleted)
        ];
    }

    private List<CompletionChecklistItem> BuildCompletionChecklist()
    {
        if (SelectedMilestone is null)
            return [];

        return
        [
            new CompletionChecklistItem(
                "All linked tasks completed",
                $"{SelectedMilestone.CompletedTaskCount} of {SelectedMilestone.LinkedTaskCount} linked tasks are complete.",
                SelectedMilestone.LinkedTaskCount > 0 && SelectedMilestone.CompletedTaskCount >= SelectedMilestone.LinkedTaskCount),

            new CompletionChecklistItem(
                "Blockers resolved",
                SelectedMilestone.BlockedTaskCount == 0 ? "No active blockers remain." : $"{SelectedMilestone.BlockedTaskCount} blocker(s) still need attention.",
                SelectedMilestone.BlockedTaskCount == 0),

            new CompletionChecklistItem(
                "Delayed tasks reviewed",
                SelectedMilestone.DelayedTaskCount == 0 ? "No delayed linked tasks remain." : $"{SelectedMilestone.DelayedTaskCount} delayed linked task(s) still exist.",
                SelectedMilestone.DelayedTaskCount == 0),

            new CompletionChecklistItem(
                "Health score acceptable",
                $"Current health score is {SelectedMilestone.HealthScore}/100.",
                SelectedMilestone.HealthScore >= 70),

            new CompletionChecklistItem(
                "Risk level acceptable",
                $"Current risk score is {SelectedMilestone.RiskScore}/100.",
                SelectedMilestone.RiskScore < 70)
        ];
    }

    private List<ImpactReviewItem> BuildImpactReview()
    {
        if (SelectedMilestone is null)
            return [];

        return
        [
            new ImpactReviewItem(
                "Schedule Impact",
                BuildDeadlineDescription(SelectedMilestone),
                GetDeadlineLabel(SelectedMilestone),
                "badge-info",
                "impact-icon calendar",
                "e-icons e-calendar"),

            new ImpactReviewItem(
                "Budget Impact",
                "Budget review is based on linked task baseline and additional cost exposure.",
                "Tracked",
                "badge-success",
                "impact-icon money",
                "e-icons e-dollar"),

            new ImpactReviewItem(
                "Open Risks",
                BuildRiskDescription(SelectedMilestone),
                GetRiskLabel(SelectedMilestone.RiskScore),
                GetRiskBadgeClass(SelectedMilestone.RiskScore),
                "impact-icon warning",
                "e-icons e-warning"),

            new ImpactReviewItem(
                "Remaining Dependencies",
                $"{_model.SelectedMilestoneTasks.Count(item => !string.IsNullOrWhiteSpace(item.ParentTaskId))} linked tasks have parent relationships.",
                "Informational",
                "badge-info",
                "impact-icon dependency",
                "e-icons e-link")
        ];
    }

    private static string BuildRingStyle(decimal value)
    {
        value = ClampDecimal(value, 0, 100);
        return $"--ring-value:{value.ToString("0.##", CultureInfo.InvariantCulture)}%;";
    }

    private static string ProgressWidth(decimal value)
    {
        value = ClampDecimal(value, 0, 100);
        return $"{value.ToString("0.##", CultureInfo.InvariantCulture)}%";
    }

    private static string ProgressWidth(int value)
    {
        value = Math.Clamp(value, 0, 100);
        return $"{value}%";
    }

    private static string FormatPercent(decimal value)
    {
        return $"{ClampDecimal(value, 0, 100):0.##}%";
    }

    private static string FormatNumber(decimal value)
    {
        return value.ToString("N0", CultureInfo.InvariantCulture);
    }

    private static string FormatMoney(decimal value)
    {
        return $"KSh {value:N2}";
    }

    private static string FormatDate(DateTime? date)
    {
        return date.HasValue
            ? date.Value.ToString("dd MMM yyyy", CultureInfo.InvariantCulture)
            : "—";
    }

    private static string SafeText(string? value, string fallback)
    {
        return string.IsNullOrWhiteSpace(value)
            ? fallback
            : value.Trim();
    }

    private static decimal CalculateRatio(int value, int total)
    {
        if (total <= 0)
            return 0;

        return Math.Round((decimal)value / total * 100, 2);
    }

    private decimal CalculateLinkDraftContribution()
    {
        if (!_linkDrafts.Any())
            return 0;

        var totalWeight = _linkDrafts.Sum(item => item.Weight);

        if (totalWeight <= 0)
            return 0;

        return Math.Round(
            _linkDrafts.Sum(item => item.Progress * item.Weight) / totalWeight,
            2);
    }

    private static decimal ClampDecimal(decimal value, decimal min, decimal max)
    {
        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private static bool Contains(string? source, string search)
    {
        if (string.IsNullOrWhiteSpace(source))
            return false;

        return source.Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private string GetTabButtonClass(string tabKey)
    {
        return _activeTab.Equals(tabKey, StringComparison.OrdinalIgnoreCase)
            ? "milestone-tab active"
            : "milestone-tab";
    }

    private string GetMilestoneCardClass(ProjectMilestoneModel milestone)
    {
        var selectedClass = SelectedMilestone?.MilestoneCode.Equals(
            milestone.MilestoneCode,
            StringComparison.OrdinalIgnoreCase) == true
                ? " selected"
                : string.Empty;

        return $"milestone-nav-card {GetStatusCssSuffix(milestone.Status)}{selectedClass}";
    }

    private static string GetStatusCssSuffix(string? status)
    {
        if (status?.Equals(MilestoneStatuses.Completed, StringComparison.OrdinalIgnoreCase) == true)
            return "completed";

        if (status?.Equals(MilestoneStatuses.InProgress, StringComparison.OrdinalIgnoreCase) == true)
            return "progress";

        if (status?.Equals(MilestoneStatuses.AtRisk, StringComparison.OrdinalIgnoreCase) == true)
            return "risk";

        if (status?.Equals(MilestoneStatuses.Delayed, StringComparison.OrdinalIgnoreCase) == true)
            return "delayed";

        return "default";
    }

    private static string GetStatusBadgeClass(string? status)
    {
        return $"status-badge {GetStatusCssSuffix(status)}";
    }

    private static string GetRiskBadgeClass(int riskScore)
    {
        if (riskScore >= 75)
            return "badge-danger";

        if (riskScore >= 50)
            return "badge-warning";

        return "badge-success";
    }

    private static string GetRiskLabel(int riskScore)
    {
        if (riskScore >= 75)
            return "High";

        if (riskScore >= 50)
            return "Moderate";

        return "Low";
    }

    private static string GetHealthBadgeClass(int healthScore)
    {
        if (healthScore >= 75)
            return "badge-success";

        if (healthScore >= 50)
            return "badge-warning";

        return "badge-danger";
    }

    private static string GetHealthLabel(int healthScore)
    {
        if (healthScore >= 75)
            return "Good";

        if (healthScore >= 50)
            return "Watch";

        return "Poor";
    }

    private static string BuildRiskDescription(ProjectMilestoneModel milestone)
    {
        if (milestone.RiskScore >= 75)
            return "High risk milestone. Delays, blockers, or critical task exposure need immediate attention.";

        if (milestone.RiskScore >= 50)
            return "Moderate risk milestone. Monitor linked tasks and resolve open pressure points.";

        return "Low risk milestone. Current delivery conditions appear controlled.";
    }

    private static string BuildHealthDescription(ProjectMilestoneModel milestone)
    {
        if (milestone.HealthScore >= 75)
            return "Overall milestone health is good.";

        if (milestone.HealthScore >= 50)
            return "Milestone health needs monitoring.";

        return "Milestone health is weak and requires corrective action.";
    }

    private static string BuildReadinessMessage(ProjectMilestoneModel milestone)
    {
        if (milestone.LinkedTaskCount <= 0)
            return "No linked tasks have been added yet. Link tasks to calculate readiness.";

        if (milestone.CompletedTaskCount >= milestone.LinkedTaskCount &&
            milestone.BlockedTaskCount == 0 &&
            milestone.DelayedTaskCount == 0)
        {
            return "All required work appears ready for milestone completion review.";
        }

        return "Monitor remaining tasks, blockers, and open risks before closing this milestone.";
    }

    private static string BuildBlockerDescription(ProjectMilestoneModel milestone)
    {
        if (milestone.BlockedTaskCount <= 0)
            return "No active blockers have been detected.";

        return $"{milestone.BlockedTaskCount} blocker(s) require attention before confident milestone closure.";
    }

    private static string BuildRecommendation(ProjectMilestoneModel milestone)
    {
        if (milestone.BlockedTaskCount > 0)
            return "Resolve active blockers before completing this milestone.";

        if (milestone.DelayedTaskCount > 0)
            return "Review delayed linked tasks and confirm whether completion should be postponed or justified.";

        if (milestone.RiskScore >= 70)
            return "Review risk drivers and confirm mitigation actions before milestone closure.";

        if (milestone.CompletedTaskCount < milestone.LinkedTaskCount)
            return "Continue tracking incomplete linked tasks until readiness improves.";

        return "Milestone appears ready for completion review.";
    }

    private static string GetDeadlineHeadline(ProjectMilestoneModel milestone)
    {
        if (!milestone.PlannedFinishDate.HasValue)
            return "No date set";

        var days = (milestone.PlannedFinishDate.Value.Date - DateTime.Today).Days;

        if (days < 0)
            return $"{Math.Abs(days)} days late";

        if (days == 0)
            return "Due today";

        return $"{days} days";
    }

    private static string GetDeadlineLabel(ProjectMilestoneModel milestone)
    {
        if (!milestone.PlannedFinishDate.HasValue)
            return "Unknown";

        var days = (milestone.PlannedFinishDate.Value.Date - DateTime.Today).Days;

        if (days < 0)
            return "Late";

        if (days <= 3)
            return "High";

        if (days <= 7)
            return "Medium";

        return "Normal";
    }

    private static string GetDeadlineBadgeClass(ProjectMilestoneModel milestone)
    {
        var label = GetDeadlineLabel(milestone);

        return label switch
        {
            "Late" => "badge-danger",
            "High" => "badge-danger",
            "Medium" => "badge-warning",
            _ => "badge-success"
        };
    }

    private static string BuildDeadlineDescription(ProjectMilestoneModel milestone)
    {
        if (!milestone.PlannedFinishDate.HasValue)
            return "No planned finish date has been set.";

        var days = (milestone.PlannedFinishDate.Value.Date - DateTime.Today).Days;

        if (days < 0 && milestone.Progress < 100)
            return "Milestone is past planned finish date and is not complete.";

        if (days <= 3 && milestone.Progress < 90)
            return "Milestone is close to deadline with remaining work still open.";

        return "Deadline pressure is currently manageable.";
    }

    private static int GetDeadlinePressureValue(ProjectMilestoneModel milestone)
    {
        if (!milestone.PlannedFinishDate.HasValue)
            return 10;

        var days = (milestone.PlannedFinishDate.Value.Date - DateTime.Today).Days;

        if (days < 0)
            return 100;

        if (days <= 3)
            return 85;

        if (days <= 7)
            return 60;

        return 30;
    }

    private static string GetCompletionPolicyDisplay(string? policy)
    {
        if (policy?.Equals(MilestoneCompletionPolicies.AllowWithJustification, StringComparison.OrdinalIgnoreCase) == true)
            return "Allow with justification";

        return "Require linked tasks complete";
    }

    private static string GetDateVarianceLabel(ProjectMilestoneModel milestone)
    {
        if (!milestone.BaselineFinishDate.HasValue || !milestone.PlannedFinishDate.HasValue)
            return "No variance";

        var days = (milestone.PlannedFinishDate.Value.Date - milestone.BaselineFinishDate.Value.Date).Days;

        if (days == 0)
            return "On baseline";

        return days > 0
            ? $"+{days} day(s)"
            : $"{days} day(s)";
    }

    private static string GetTaskRiskBadgeClass(MilestoneTaskModel? task)
    {
        if (task is null)
            return "task-risk low";

        if (task.IsDelayed)
            return "task-risk high";

        if (task.Priority.Equals(MilestonePriorities.Critical, StringComparison.OrdinalIgnoreCase) ||
            task.Priority.Equals(MilestonePriorities.High, StringComparison.OrdinalIgnoreCase))
        {
            return "task-risk moderate";
        }

        return "task-risk low";
    }

    private static string GetTaskRiskLabel(MilestoneTaskModel? task)
    {
        if (task is null)
            return "Low";

        if (task.IsDelayed)
            return "High";

        if (task.Priority.Equals(MilestonePriorities.Critical, StringComparison.OrdinalIgnoreCase) ||
            task.Priority.Equals(MilestonePriorities.High, StringComparison.OrdinalIgnoreCase))
        {
            return "Moderate";
        }

        return "Low";
    }

    private static string GetTimelineNodeClass(TimelineNode node)
    {
        return node.IsComplete
            ? "timeline-node complete"
            : "timeline-node";
    }

    private static string GetTimelineBoardCardClass(TimelineNode node)
    {
        return node.IsComplete
            ? "timeline-board-card complete"
            : "timeline-board-card";
    }

    private string GetOwnerPreviewText()
    {
        return _milestoneForm.OwnerResourceId.HasValue
            ? $"Resource #{_milestoneForm.OwnerResourceId.Value}"
            : "Not selected";
    }

    private string GetCompletionWarningClass()
    {
        return CanForceCompleteWithJustification
            ? "completion-warning-card warning"
            : "completion-warning-card success";
    }

    private string GetCompletionReadinessHeadline()
    {
        return CanForceCompleteWithJustification
            ? "Completion Allowed with Conditions"
            : "Completion Ready";
    }

    private string GetCompletionReadinessMessage()
    {
        return CanForceCompleteWithJustification
            ? "This milestone has open conditions. Review all items before proceeding."
            : "All main readiness checks are currently satisfied.";
    }

    private static string GetChecklistIconClass(bool isPassed)
    {
        return isPassed
            ? "check-icon passed"
            : "check-icon failed";
    }

    private static string EscapeCsv(string? value)
    {
        value ??= string.Empty;

        if (value.Contains(',') || value.Contains('"') || value.Contains('\n'))
            return $"\"{value.Replace("\"", "\"\"")}\"";

        return value;
    }

    private async Task ShowAlertAsync(string message)
    {
        if (ToastObj is null)
        {
            await JS.InvokeVoidAsync("alert", message);
            return;
        }

        await ToastObj.ShowAsync(new ToastModel
        {
            Title = "Milestone",
            Content = message,
            CssClass = "e-toast-danger",
            Icon = "e-error toast-icons"
        });
    }
    private static bool IsCriticalMilestoneTask(MilestoneTaskModel? task)
    {
        if (task is null)
            return false;

        if (task.IsDelayed)
            return true;

        if (task.Priority.Equals(MilestonePriorities.Critical, StringComparison.OrdinalIgnoreCase))
            return true;

        if (task.Priority.Equals(MilestonePriorities.High, StringComparison.OrdinalIgnoreCase))
            return true;

        if (task.Status.Contains("block", StringComparison.OrdinalIgnoreCase))
            return true;

        if (task.Status.Contains("hold", StringComparison.OrdinalIgnoreCase))
            return true;

        return false;
    }
    private DateTime? GetReferenceForecastFinishDate(ProjectMilestoneModel milestone)
    {
        if (milestone.PlannedFinishDate.HasValue)
            return milestone.PlannedFinishDate;

        if (milestone.BaselineFinishDate.HasValue)
            return milestone.BaselineFinishDate;

        return milestone.ActualFinishDate;
    }

    private static string FormatReferenceShortDate(DateTime? date)
    {
        return date.HasValue
            ? date.Value.ToString("MMM dd", CultureInfo.InvariantCulture)
            : "—";
    }

    private static int GetReferenceDateVariance(ProjectMilestoneModel milestone)
    {
        if (!milestone.BaselineFinishDate.HasValue || !milestone.PlannedFinishDate.HasValue)
            return 0;

        return (milestone.PlannedFinishDate.Value.Date - milestone.BaselineFinishDate.Value.Date).Days;
    }
    private string _syncChartActualColor = "#7c3aed";

    private string SyncChartActualColor =>
        string.IsNullOrWhiteSpace(_syncChartActualColor)
            ? "#7c3aed"
            : _syncChartActualColor;
    private IEnumerable<MilestoneProgressHistoryRow> ProgressHistoryRecentRows =>
        _progressHistory
            .OrderByDescending(item => item.Timestamp)
            .Take(6);
    private void OnAuditPdfDialogClosed()
    {
        _showAuditPdfViewer = false;
        _auditPdfDocumentPath = string.Empty;
    }


    protected override async Task OnAfterRenderAsync(bool firstRender)
    {
        if (!firstRender)
            return;

        await LoadEnvironmentChartColorAsync();
        await LoadAuditPdfThemeColorAsync();
    }
    private string _auditPdfThemeHex = "#7c3aed";

    private PdfColor AuditPdfThemeColor => ConvertCssColorToPdfColor(_auditPdfThemeHex);

    private PdfColor AuditPdfThemeSoftColor => BlendPdfColor(AuditPdfThemeColor, new PdfColor(255, 255, 255), 0.88f);

    private PdfColor AuditPdfThemeLightColor => BlendPdfColor(AuditPdfThemeColor, new PdfColor(255, 255, 255), 0.72f);
    private static PdfColor ConvertCssColorToPdfColor(string? cssColor)
    {
        if (string.IsNullOrWhiteSpace(cssColor))
            return new PdfColor((byte)124, (byte)58, (byte)237);

        var value = cssColor.Trim();

        if (value.StartsWith("#", StringComparison.Ordinal))
        {
            var hex = value[1..];

            if (hex.Length == 3)
            {
                hex = string.Concat(
                    hex[0], hex[0],
                    hex[1], hex[1],
                    hex[2], hex[2]);
            }

            if (hex.Length == 6 &&
                int.TryParse(hex[..2], NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var r) &&
                int.TryParse(hex.Substring(2, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var g) &&
                int.TryParse(hex.Substring(4, 2), NumberStyles.HexNumber, CultureInfo.InvariantCulture, out var b))
            {
                return new PdfColor(ToPdfByte(r), ToPdfByte(g), ToPdfByte(b));
            }
        }

        if (value.StartsWith("rgb", StringComparison.OrdinalIgnoreCase))
        {
            var start = value.IndexOf('(');
            var end = value.IndexOf(')');

            if (start >= 0 && end > start)
            {
                var parts = value[(start + 1)..end]
                    .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                    .Take(3)
                    .Select(part => part.Replace("%", string.Empty, StringComparison.Ordinal).Trim())
                    .ToArray();

                if (parts.Length == 3 &&
                    int.TryParse(parts[0], CultureInfo.InvariantCulture, out var r) &&
                    int.TryParse(parts[1], CultureInfo.InvariantCulture, out var g) &&
                    int.TryParse(parts[2], CultureInfo.InvariantCulture, out var b))
                {
                    return new PdfColor(ToPdfByte(r), ToPdfByte(g), ToPdfByte(b));
                }
            }
        }

        return new PdfColor((byte)124, (byte)58, (byte)237);
    }
    private static PdfColor BlendPdfColor(PdfColor source, PdfColor target, float targetRatio)
    {
        targetRatio = Math.Clamp(targetRatio, 0f, 1f);
        var sourceRatio = 1f - targetRatio;

        var r = (source.R * sourceRatio) + (target.R * targetRatio);
        var g = (source.G * sourceRatio) + (target.G * targetRatio);
        var b = (source.B * sourceRatio) + (target.B * targetRatio);

        return new PdfColor(ToPdfByte(r), ToPdfByte(g), ToPdfByte(b));
    }
    private async Task LoadAuditPdfThemeColorAsync()
    {
        try
        {
            var color = await JS.InvokeAsync<string>(
                "smartHouseTheme.getCssVariable",
                ".milestone-command-page",
                "--sh-table-bg-color");

            if (!string.IsNullOrWhiteSpace(color))
                _auditPdfThemeHex = color.Trim();
        }
        catch
        {
            _auditPdfThemeHex = "#7c3aed";
        }
    }
    private async Task LoadEnvironmentChartColorAsync()
    {
        try
        {
            var color = await JS.InvokeAsync<string>(
                "smartHouseTheme.getCssVariable",
                ".milestone-command-page",
                "--sh-table-bg-color");

            if (!string.IsNullOrWhiteSpace(color))
            {
                _syncChartActualColor = color.Trim();
                await InvokeAsync(StateHasChanged);
            }
        }
        catch
        {
            _syncChartActualColor = "#7c3aed";
        }
    }
    private IReadOnlyList<SyncProgressChartPoint> BuildSyncProgressActualSeries()
    {
        if (SelectedMilestone is null)
            return [];

        var historyRows = _progressHistory
            .OrderBy(item => item.Timestamp)
            .ToList();

        if (historyRows.Any())
        {
            var result = historyRows
                .Select(item => new SyncProgressChartPoint
                {
                    Timestamp = item.Timestamp,
                    Progress = ClampDecimal(item.Progress, 0, 100),
                    Label = SafeText(item.TaskName, "Progress update")
                })
                .ToList();

            var startDate = GetSyncProgressStartDate();

            if (result.First().Timestamp.Date > startDate.Date || result.First().Progress > 0)
            {
                result.Insert(0, new SyncProgressChartPoint
                {
                    Timestamp = startDate,
                    Progress = 0,
                    Label = "Milestone start"
                });
            }

            return result;
        }

        var start = GetSyncProgressStartDate();
        var current = GetSyncProgressCurrentDate();

        if (current <= start)
            current = start.AddDays(1);

        return
        [
            new SyncProgressChartPoint
        {
            Timestamp = start,
            Progress = 0,
            Label = "Milestone start"
        },
        new SyncProgressChartPoint
        {
            Timestamp = current,
            Progress = ClampDecimal(SelectedMilestone.Progress, 0, 100),
            Label = "Current milestone progress"
        }
        ];
    }

    private IReadOnlyList<SyncProgressChartPoint> BuildSyncProgressForecastSeries()
    {
        var start = GetSyncProgressStartDate();
        var finish = GetSyncProgressForecastFinishDate();

        return BuildSyncExpectedProgressSeries(start, finish, "Forecast");
    }

    private IReadOnlyList<SyncProgressChartPoint> BuildSyncProgressBaselineSeries()
    {
        var start = GetSyncProgressStartDate();
        var finish = SelectedMilestone?.BaselineFinishDate?.Date
                     ?? SelectedMilestone?.PlannedFinishDate?.Date
                     ?? DateTime.Today.AddMonths(2);

        return BuildSyncExpectedProgressSeries(start, finish, "Baseline");
    }

    private static IReadOnlyList<SyncProgressChartPoint> BuildSyncExpectedProgressSeries(
        DateTime start,
        DateTime finish,
        string label)
    {
        if (finish <= start)
            finish = start.AddDays(1);

        var middle = start.AddTicks((finish - start).Ticks / 2);

        return
        [
            new SyncProgressChartPoint
        {
            Timestamp = start,
            Progress = 0,
            Label = $"{label} start"
        },
        new SyncProgressChartPoint
        {
            Timestamp = middle,
            Progress = 50,
            Label = $"{label} midpoint"
        },
        new SyncProgressChartPoint
        {
            Timestamp = finish,
            Progress = 100,
            Label = $"{label} finish"
        }
        ];
    }

    private DateTime GetSyncProgressStartDate()
    {
        if (SelectedMilestone?.PlannedStartDate.HasValue == true)
            return SelectedMilestone.PlannedStartDate.Value.Date;

        if (_progressHistory.Any())
            return _progressHistory.Min(item => item.Timestamp).Date;

        if (SelectedMilestone?.PlannedFinishDate.HasValue == true)
            return SelectedMilestone.PlannedFinishDate.Value.Date.AddMonths(-3);

        return DateTime.Today.AddMonths(-3);
    }

    private DateTime GetSyncProgressCurrentDate()
    {
        if (_progressHistory.Any())
            return _progressHistory.Max(item => item.Timestamp).Date;

        if (SelectedMilestone?.ActualFinishDate.HasValue == true)
            return SelectedMilestone.ActualFinishDate.Value.Date;

        return DateTime.Today;
    }

    private DateTime GetSyncProgressForecastFinishDate()
    {
        if (SelectedMilestone?.PlannedFinishDate.HasValue == true)
            return SelectedMilestone.PlannedFinishDate.Value.Date;

        if (SelectedMilestone?.BaselineFinishDate.HasValue == true)
            return SelectedMilestone.BaselineFinishDate.Value.Date;

        return DateTime.Today.AddMonths(2);
    }

    private string GetSyncProgressDateRangeLabel()
    {
        var start = GetSyncProgressStartDate();

        var endCandidates = new[]
        {
        GetSyncProgressCurrentDate(),
        GetSyncProgressForecastFinishDate(),
        SelectedMilestone?.BaselineFinishDate?.Date ?? DateTime.MinValue
    };

        var end = endCandidates.Max();

        if (end <= start)
            end = start.AddDays(1);

        return $"{start:dd MMM yyyy} - {end:dd MMM yyyy}";
    }

    private List<SyncProgressStatusTimelineRow> BuildSyncProgressStatusTimeline()
    {
        if (SelectedMilestone is null)
            return [];

        var latestHistory = _progressHistory
            .OrderByDescending(item => item.Timestamp)
            .FirstOrDefault();

        var currentDateText = latestHistory is null
            ? FormatDate(DateTime.Today)
            : FormatDate(latestHistory.Timestamp);

        var variance = GetDateVarianceLabel(SelectedMilestone);

        return
        [
            new SyncProgressStatusTimelineRow(
            "Current Progress",
            currentDateText,
            "Milestone progress currently recorded from linked task movement.",
            FormatPercent(SelectedMilestone.Progress),
            "progress-status-row actual"),

        new SyncProgressStatusTimelineRow(
            "Forecast Position",
            FormatDate(GetSyncProgressForecastFinishDate()),
            $"Current forecast variance is {variance}.",
            variance,
            "progress-status-row forecast"),

        new SyncProgressStatusTimelineRow(
            "Health Score",
            FormatDate(DateTime.Today),
            BuildHealthDescription(SelectedMilestone),
            $"{SelectedMilestone.HealthScore} / 100",
            "progress-status-row health"),

        new SyncProgressStatusTimelineRow(
            "Risk Score",
            FormatDate(DateTime.Today),
            BuildRiskDescription(SelectedMilestone),
            $"{SelectedMilestone.RiskScore} / 100",
            "progress-status-row risk"),

        new SyncProgressStatusTimelineRow(
            "Deadline Pressure",
            FormatDate(DateTime.Today),
            BuildDeadlineDescription(SelectedMilestone),
            GetDeadlineLabel(SelectedMilestone),
            "progress-status-row deadline")
        ];
    }

    private sealed class SyncProgressChartPoint
    {
        public DateTime Timestamp { get; set; }

        public decimal Progress { get; set; }

        public string Label { get; set; } = string.Empty;
    }

    private sealed record SyncProgressStatusTimelineRow(
        string Title,
        string DateText,
        string Description,
        string Value,
        string CssClass);
    private static string CleanMilestoneDescription(string? description)
    {
        if (string.IsNullOrWhiteSpace(description))
            return "No description has been provided for this milestone.";

        var value = description
            .Replace("<p>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("</p>", string.Empty, StringComparison.OrdinalIgnoreCase)
            .Replace("<br>", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("<br/>", " ", StringComparison.OrdinalIgnoreCase)
            .Replace("<br />", " ", StringComparison.OrdinalIgnoreCase)
            .Trim();

        return string.IsNullOrWhiteSpace(value)
            ? "No description has been provided for this milestone."
            : value;
    }
    private static string GetReferenceVarianceTextClass(ProjectMilestoneModel milestone)
    {
        var variance = GetReferenceDateVariance(milestone);

        if (variance > 0)
            return "reference-danger-text";

        if (variance < 0)
            return "reference-success-text";

        return "reference-muted-text";
    }

    private List<TimelineNode> BuildReferenceDeliveryTimelineNodes()
    {
        if (SelectedMilestone is null)
            return [];

        var plannedStart = SelectedMilestone.PlannedStartDate;
        var plannedFinish = SelectedMilestone.PlannedFinishDate;
        var baselineFinish = SelectedMilestone.BaselineFinishDate;
        var actualFinish = SelectedMilestone.ActualFinishDate;

        var kickoffDate = plannedStart?.AddDays(-45) ?? plannedFinish?.AddDays(-90);
        var handoverDate = baselineFinish?.AddDays(120) ?? plannedFinish?.AddDays(120);

        return
        [
            new TimelineNode(
            "✓",
            "Project Kickoff",
            FormatReferenceShortDate(kickoffDate),
            "Project kickoff before milestone delivery.",
            SelectedMilestone.Progress > 0),

        new TimelineNode(
            "✓",
            "Foundation Start",
            FormatReferenceShortDate(plannedStart),
            "Milestone execution start.",
            SelectedMilestone.Progress > 0),

        new TimelineNode(
            "●",
            SelectedMilestone.MilestoneName,
            FormatReferenceShortDate(plannedFinish),
            "Current selected milestone checkpoint.",
            SelectedMilestone.Progress >= 1),

        new TimelineNode(
            "○",
            "Structure Complete",
            FormatReferenceShortDate(plannedFinish?.AddDays(28)),
            "Next major delivery checkpoint.",
            SelectedMilestone.Progress >= 75),

        new TimelineNode(
            "○",
            "Roofing Ready",
            FormatReferenceShortDate(plannedFinish?.AddDays(56)),
            "Roofing readiness checkpoint.",
            SelectedMilestone.Progress >= 90),

        new TimelineNode(
            "○",
            "Project Handover",
            FormatReferenceShortDate(handoverDate),
            "Final handover milestone.",
            SelectedMilestone.IsCompleted && actualFinish.HasValue)
        ];
    }

    private List<ReferenceTimelineComparisonRow> BuildReferenceDeliveryComparisonRows()
    {
        var nodes = BuildReferenceDeliveryTimelineNodes();

        if (SelectedMilestone is null || nodes.Count == 0)
            return [];

        var varianceDays = GetReferenceDateVariance(SelectedMilestone);

        var baselineValues = nodes
            .Select(item => item.DateText)
            .ToList();

        var forecastValues = nodes
            .Select((item, index) =>
            {
                if (index == 2 && SelectedMilestone.PlannedFinishDate.HasValue)
                    return FormatReferenceShortDate(SelectedMilestone.PlannedFinishDate.Value.AddDays(Math.Max(varianceDays, 0)));

                if (index > 2 && SelectedMilestone.PlannedFinishDate.HasValue)
                    return FormatReferenceShortDate(SelectedMilestone.PlannedFinishDate.Value.AddDays(index * 28 + Math.Max(varianceDays, 0)));

                return item.DateText;
            })
            .ToList();

        var actualValues = nodes
            .Select(item => item.IsComplete ? item.DateText : "—")
            .ToList();

        return
        [
            new ReferenceTimelineComparisonRow("Baseline", "baseline", baselineValues),
        new ReferenceTimelineComparisonRow("Forecast", "forecast", forecastValues),
        new ReferenceTimelineComparisonRow("Actual", "actual", actualValues)
        ];
    }

    private List<ReferenceInfoRow> BuildReferenceUpcomingWindowRows()
    {
        var rows = _model.SelectedMilestoneTasks
            .Where(item => item.BaselineEndDate.HasValue)
            .OrderBy(item => item.BaselineEndDate)
            .Take(2)
            .Select(item => new ReferenceInfoRow(
                item.TaskName,
                $"Target finish: {FormatReferenceShortDate(item.BaselineEndDate)}",
                item.IsDelayed ? "Delayed" : "On Track",
                item.IsDelayed ? "reference-danger-text" : "reference-success-text"))
            .ToList();

        if (rows.Count > 0)
            return rows;

        if (SelectedMilestone is null)
            return [];

        return
        [
            new ReferenceInfoRow(
            "Planned Finish",
            "Current planned milestone finish.",
            FormatReferenceShortDate(SelectedMilestone.PlannedFinishDate),
            "reference-muted-text"),

        new ReferenceInfoRow(
            "Baseline Finish",
            "Original delivery baseline.",
            FormatReferenceShortDate(SelectedMilestone.BaselineFinishDate),
            "reference-muted-text")
        ];
    }

    private List<ReferenceInfoRow> BuildReferenceScheduleVarianceRows()
    {
        if (SelectedMilestone is null)
            return [];

        var variance = GetReferenceDateVariance(SelectedMilestone);

        return
        [
            new ReferenceInfoRow(
            SelectedMilestone.MilestoneName,
            "Current milestone forecast variance.",
            variance == 0 ? "On baseline" : $"{variance:+#;-#;0} days",
            variance > 0 ? "reference-danger-text" : variance < 0 ? "reference-success-text" : "reference-muted-text"),

        new ReferenceInfoRow(
            "Deadline Pressure",
            "Current deadline pressure level.",
            GetDeadlineLabel(SelectedMilestone),
            GetDeadlinePressureValue(SelectedMilestone) >= 70 ? "reference-danger-text" : "reference-success-text"),

        new ReferenceInfoRow(
            "Health Readiness",
            "Current health score.",
            $"{SelectedMilestone.HealthScore} / 100",
            SelectedMilestone.HealthScore >= 70 ? "reference-success-text" : "reference-danger-text")
        ];
    }

    private List<ReferenceInfoRow> BuildReferenceDependencyWatchRows()
    {
        if (SelectedMilestone is null)
            return [];

        return
        [
            new ReferenceInfoRow(
            SelectedMilestone.MilestoneName,
            "Total linked task dependencies.",
            SelectedMilestone.LinkedTaskCount.ToString(CultureInfo.InvariantCulture),
            "reference-success-text"),

        new ReferenceInfoRow(
            "Blocked Tasks",
            "Tasks blocking milestone progress.",
            SelectedMilestone.BlockedTaskCount.ToString(CultureInfo.InvariantCulture),
            SelectedMilestone.BlockedTaskCount > 0 ? "reference-danger-text" : "reference-success-text"),

        new ReferenceInfoRow(
            "Delayed Tasks",
            "Linked tasks currently delayed.",
            SelectedMilestone.DelayedTaskCount.ToString(CultureInfo.InvariantCulture),
            SelectedMilestone.DelayedTaskCount > 0 ? "reference-danger-text" : "reference-success-text")
        ];
    }

    private static string GetReferenceTimelineNodeClass(TimelineNode node, int index)
    {
        var css = "reference-delivery-node";

        if (node.IsComplete)
            css += " complete";

        if (index == 2)
            css += " current";

        return css;
    }
    private string _auditSearchText = string.Empty;
    private string _auditActivityType = AuditFilterAllValue;
    private string _auditActor = AuditFilterAllValue;
    private DateTime? _auditStartDate;
    private DateTime? _auditEndDate;

    private bool _showAuditPdfViewer;
    private string _auditPdfDocumentPath = string.Empty;

    private const string AuditFilterAllValue = "__ALL__";

    private int FilteredAuditCount => FilteredAuditTrail.Count;

    private bool HasAuditFilters =>
        !string.IsNullOrWhiteSpace(_auditSearchText) ||
        !string.Equals(_auditActivityType, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase) ||
        !string.Equals(_auditActor, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase) ||
        _auditStartDate.HasValue ||
        _auditEndDate.HasValue;
    private int LinkedDirectTaskCount =>
    _model.SelectedMilestoneTasks.Count(item =>
        item.LinkType.Equals(MilestoneTaskLinkTypes.Required, StringComparison.OrdinalIgnoreCase));

    private int LinkedSupportingTaskCount =>
        _model.SelectedMilestoneTasks.Count(item =>
            item.LinkType.Equals(MilestoneTaskLinkTypes.Supporting, StringComparison.OrdinalIgnoreCase));

    private int LinkedOptionalTaskCount =>
        _model.SelectedMilestoneTasks.Count(item =>
            item.LinkType.Equals(MilestoneTaskLinkTypes.Optional, StringComparison.OrdinalIgnoreCase));

    private decimal LinkedCombinedWorkHours =>
        _model.SelectedMilestoneTasks.Sum(item => item.BaselineWorkHours);

    private decimal LinkedWeightedProgress =>
        _model.SelectedMilestoneTasks.Any()
            ? Math.Round(_model.SelectedMilestoneTasks.Average(item => item.Progress), 2)
            : 0;

    private decimal LinkedTotalCostExposure =>
        _model.SelectedMilestoneTasks.Sum(item => item.BaselineCost + item.AdditionalCost);

    private int AuditTotalEvents =>
        _model.SelectedMilestoneHistory.Count;

    private int AuditUserEvents =>
        _model.SelectedMilestoneHistory.Count(item =>
            !SafeText(item.PerformedByUserId, string.Empty)
                .Equals("System", StringComparison.OrdinalIgnoreCase));

    private int AuditSystemEvents =>
        _model.SelectedMilestoneHistory.Count(item =>
            SafeText(item.PerformedByUserId, string.Empty)
                .Equals("System", StringComparison.OrdinalIgnoreCase));

    private int AuditLinkEvents =>
        _model.SelectedMilestoneHistory.Count(item =>
            SafeText(item.ActionType, string.Empty)
                .Contains("link", StringComparison.OrdinalIgnoreCase));

    private int AuditRemovalEvents =>
        _model.SelectedMilestoneHistory.Count(item =>
            SafeText(item.ActionType, string.Empty)
                .Contains("remove", StringComparison.OrdinalIgnoreCase));

    private int AuditMilestoneEvents =>
        _model.SelectedMilestoneHistory.Count(item =>
            SafeText(item.FieldName, string.Empty)
                .Contains("milestone", StringComparison.OrdinalIgnoreCase) ||
            SafeText(item.ActionType, string.Empty)
                .Contains("created", StringComparison.OrdinalIgnoreCase));
    private IEnumerable<string> AuditActivityTypeOptions =>
    _model.SelectedMilestoneHistory
        .Select(x => SafeText(x.ActionType, "Updated"))
        .Where(x => !string.IsNullOrWhiteSpace(x))
        .Distinct(StringComparer.OrdinalIgnoreCase)
        .OrderBy(x => x);

    private IEnumerable<string> AuditActorOptions =>
        _model.SelectedMilestoneHistory
            .Select(x => SafeText(x.PerformedByUserId, "System"))
            .Where(x => !string.IsNullOrWhiteSpace(x))
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(x => x);

    private List<MilestoneHistoryModel> FilteredAuditTrail =>
        _model.SelectedMilestoneHistory
            .Where(MatchesAuditSearch)
            .Where(MatchesAuditDateRange)
            .Where(MatchesAuditActivityType)
            .Where(MatchesAuditActor)
            .OrderByDescending(x => x.PerformedAtUtc)
            .ToList();
    private bool MatchesAuditSearch(MilestoneHistoryModel row)
    {
        if (string.IsNullOrWhiteSpace(_auditSearchText))
            return true;

        var search = _auditSearchText.Trim();

        return Contains(row.PerformedByUserId, search) ||
               Contains(row.ActionType, search) ||
               Contains(row.FieldName, search) ||
               Contains(row.Remarks, search) ||
               Contains(row.OldValue, search) ||
               Contains(row.NewValue, search) ||
               row.PerformedAtUtc.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture)
                   .Contains(search, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesAuditDateRange(MilestoneHistoryModel row)
    {
        var date = row.PerformedAtUtc.Date;

        if (_auditStartDate.HasValue && date < _auditStartDate.Value.Date)
            return false;

        if (_auditEndDate.HasValue && date > _auditEndDate.Value.Date)
            return false;

        return true;
    }

    private bool MatchesAuditActivityType(MilestoneHistoryModel row)
    {
        if (string.Equals(_auditActivityType, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase))
            return true;

        return SafeText(row.ActionType, string.Empty)
            .Equals(_auditActivityType, StringComparison.OrdinalIgnoreCase);
    }

    private bool MatchesAuditActor(MilestoneHistoryModel row)
    {
        if (string.Equals(_auditActor, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase))
            return true;

        return SafeText(row.PerformedByUserId, "System")
            .Equals(_auditActor, StringComparison.OrdinalIgnoreCase);
    }

    private void OnAuditSearchChanged(InputEventArgs args)
    {
        _auditSearchText = args.Value?.ToString() ?? string.Empty;
    }

    private void OnAuditDateRangeChanged(RangePickerEventArgs<DateTime?> args)
    {
        _auditStartDate = args.StartDate;
        _auditEndDate = args.EndDate;
    }

    private void ClearAuditFilters()
    {
        _auditSearchText = string.Empty;
        _auditActivityType = AuditFilterAllValue;
        _auditActor = AuditFilterAllValue;
        _auditStartDate = null;
        _auditEndDate = null;
    }

    private string GetAuditDateRangeLabel()
    {
        if (!_auditStartDate.HasValue && !_auditEndDate.HasValue)
            return "Date range";

        if (_auditStartDate.HasValue && _auditEndDate.HasValue)
            return $"{_auditStartDate.Value:dd MMM yyyy} - {_auditEndDate.Value:dd MMM yyyy}";

        if (_auditStartDate.HasValue)
            return $"From {_auditStartDate.Value:dd MMM yyyy}";

        return $"Until {_auditEndDate!.Value:dd MMM yyyy}";
    }
    private List<AuditFilterOption> AuditActivityTypeDropDown =>
    [
        new("All Activity Types", AuditFilterAllValue),
        .. AuditActivityTypeOptions.Select(x => new AuditFilterOption(x, x))
    ];

    private List<AuditFilterOption> AuditActorDropDown =>
    [
        new("All Actors", AuditFilterAllValue),
    .. AuditActorOptions.Select(x => new AuditFilterOption(x, x))
    ];
    private async Task OpenAuditPdfPreviewAsync()
    {
        if (SelectedMilestone is null)
        {
            await ShowAlertAsync("Select a milestone before exporting audit trail.");
            return;
        }

        var rows = FilteredAuditTrail;

        if (!rows.Any())
        {
            await ShowAlertAsync("No audit records match the current filters.");
            return;
        }

        var pdfBytes = BuildAuditTrailPdf(rows);
        _auditPdfDocumentPath = $"data:application/pdf;base64,{Convert.ToBase64String(pdfBytes)}";
        _showAuditPdfViewer = true;
    }

    private void CloseAuditPdfPreview()
    {
        _showAuditPdfViewer = false;
        _auditPdfDocumentPath = string.Empty;
    }

    private byte[] BuildAuditTrailPdf(IReadOnlyList<MilestoneHistoryModel> rows)
    {
        using var document = new PdfDocument();

        document.PageSettings.Orientation = PdfPageOrientation.Landscape;
        document.PageSettings.Margins.All = 26;

        var page = document.Pages.Add();
        var graphics = page.Graphics;
        var clientSize = page.GetClientSize();

        var themeColor = AuditPdfThemeColor;
        var themeSoftColor = AuditPdfThemeSoftColor;
        var themeLightColor = AuditPdfThemeLightColor;

        var themeBrush = new PdfSolidBrush(themeColor);
        var themeSoftBrush = new PdfSolidBrush(themeSoftColor);
        var themeLightBrush = new PdfSolidBrush(themeLightColor);

        var darkBrush = new PdfSolidBrush(new PdfColor(15, 23, 42));
        var mutedBrush = new PdfSolidBrush(new PdfColor(71, 85, 105));
        var borderPen = new PdfPen(new PdfColor(226, 232, 240), 0.8f);
        var softLinePen = new PdfPen(new PdfColor(241, 245, 249), 0.8f);
        var whiteBrush = PdfBrushes.White;

        var titleFont = new PdfStandardFont(PdfFontFamily.Helvetica, 22, PdfFontStyle.Bold);
        var subtitleFont = new PdfStandardFont(PdfFontFamily.Helvetica, 10.5f, PdfFontStyle.Regular);
        var metaFont = new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Regular);
        var metaBoldFont = new PdfStandardFont(PdfFontFamily.Helvetica, 9.5f, PdfFontStyle.Bold);
        var cardLabelFont = new PdfStandardFont(PdfFontFamily.Helvetica, 7.8f, PdfFontStyle.Bold);
        var cardValueFont = new PdfStandardFont(PdfFontFamily.Helvetica, 13, PdfFontStyle.Bold);
        var headerFont = new PdfStandardFont(PdfFontFamily.Helvetica, 8, PdfFontStyle.Bold);
        var bodyFont = new PdfStandardFont(PdfFontFamily.Helvetica, 7.5f, PdfFontStyle.Regular);

        var pageWidth = clientSize.Width;

        // Top hero background
        graphics.DrawRectangle(
            themeSoftBrush,
            new RectangleF(0, 0, pageWidth, 92));

        graphics.DrawRectangle(
            themeBrush,
            new RectangleF(0, 0, 8, 92));

        graphics.DrawString(
            "MILESTONE GOVERNANCE REPORT",
            cardLabelFont,
            themeBrush,
            new PointF(22, 16));

        graphics.DrawString(
            "Milestone Audit Trail",
            titleFont,
            darkBrush,
            new PointF(22, 31));

        graphics.DrawString(
            $"{SelectedMilestone?.MilestoneCode} - {SelectedMilestone?.MilestoneName}",
            subtitleFont,
            mutedBrush,
            new PointF(22, 59));

        DrawPdfBadge(
            graphics,
            SafeText(SelectedMilestone?.Status, "Status"),
            pageWidth - 122,
            18,
            96,
            24,
            themeColor,
            whiteBrush,
            metaBoldFont);

        graphics.DrawString(
            $"Generated: {DateTime.Now:dd MMM yyyy HH:mm}",
            metaFont,
            mutedBrush,
            new PointF(pageWidth - 210, 50));

        graphics.DrawString(
            $"Filters: {BuildAuditPdfFilterSummary()}",
            metaFont,
            mutedBrush,
            new PointF(pageWidth - 210, 64));

        // Metric cards
        var cardTop = 108f;
        var cardHeight = 54f;
        var cardGap = 10f;
        var cardWidth = (pageWidth - (cardGap * 4)) / 5;

        DrawPdfMetricCard(
            graphics,
            "TOTAL EVENTS",
            rows.Count.ToString(CultureInfo.InvariantCulture),
            "Filtered audit records",
            0,
            cardTop,
            cardWidth,
            cardHeight,
            themeColor,
            themeLightColor,
            borderPen,
            cardLabelFont,
            cardValueFont,
            metaFont);

        DrawPdfMetricCard(
            graphics,
            "USER ACTIONS",
            rows.Count(item => !SafeText(item.PerformedByUserId, "System").Equals("System", StringComparison.OrdinalIgnoreCase))
                .ToString(CultureInfo.InvariantCulture),
            "Manual actions",
            cardWidth + cardGap,
            cardTop,
            cardWidth,
            cardHeight,
            themeColor,
            themeLightColor,
            borderPen,
            cardLabelFont,
            cardValueFont,
            metaFont);

        DrawPdfMetricCard(
            graphics,
            "TASK LINK EVENTS",
            rows.Count(item => SafeText(item.ActionType, string.Empty).Contains("link", StringComparison.OrdinalIgnoreCase))
                .ToString(CultureInfo.InvariantCulture),
            "Link / unlink activity",
            (cardWidth + cardGap) * 2,
            cardTop,
            cardWidth,
            cardHeight,
            themeColor,
            themeLightColor,
            borderPen,
            cardLabelFont,
            cardValueFont,
            metaFont);

        DrawPdfMetricCard(
            graphics,
            "REMOVALS",
            rows.Count(item => SafeText(item.ActionType, string.Empty).Contains("remove", StringComparison.OrdinalIgnoreCase))
                .ToString(CultureInfo.InvariantCulture),
            "Removed task links",
            (cardWidth + cardGap) * 3,
            cardTop,
            cardWidth,
            cardHeight,
            themeColor,
            themeLightColor,
            borderPen,
            cardLabelFont,
            cardValueFont,
            metaFont);

        DrawPdfMetricCard(
            graphics,
            "DATE RANGE",
            BuildAuditPdfDateRangeText(rows),
            "Visible activity window",
            (cardWidth + cardGap) * 4,
            cardTop,
            cardWidth,
            cardHeight,
            themeColor,
            themeLightColor,
            borderPen,
            cardLabelFont,
            new PdfStandardFont(PdfFontFamily.Helvetica, 8.5f, PdfFontStyle.Bold),
            metaFont);

        // Section title above grid
        var tableTop = cardTop + cardHeight + 28;

        graphics.DrawString(
            "Traceability Register",
            new PdfStandardFont(PdfFontFamily.Helvetica, 13, PdfFontStyle.Bold),
            darkBrush,
            new PointF(0, tableTop));

        graphics.DrawString(
            "Chronological record of milestone activity, changes, task links, removals, and system/user actions.",
            metaFont,
            mutedBrush,
            new PointF(0, tableTop + 17));

        graphics.DrawLine(
            softLinePen,
            new PointF(0, tableTop + 34),
            new PointF(pageWidth, tableTop + 34));

        var grid = new PdfGrid();
        grid.Style.CellPadding = new PdfPaddings(5, 5, 5, 5);
        grid.Columns.Add(7);

        grid.Headers.Add(1);
        var header = grid.Headers[0];

        header.Cells[0].Value = "Date / Time";
        header.Cells[1].Value = "Actor";
        header.Cells[2].Value = "Action";
        header.Cells[3].Value = "Entity / Field";
        header.Cells[4].Value = "Change Summary";
        header.Cells[5].Value = "Old Value";
        header.Cells[6].Value = "New Value";

        foreach (PdfGridCell cell in header.Cells)
        {
            cell.Style.BackgroundBrush = themeBrush;
            cell.Style.TextBrush = whiteBrush;
            cell.Style.Font = headerFont;
            cell.Style.Borders.All = new PdfPen(themeColor, 0.6f);
        }

        foreach (var row in rows)
        {
            var pdfRow = grid.Rows.Add();

            pdfRow.Cells[0].Value = row.PerformedAtUtc.ToString("dd MMM yyyy HH:mm", CultureInfo.InvariantCulture);
            pdfRow.Cells[1].Value = SafeText(row.PerformedByUserId, "System");
            pdfRow.Cells[2].Value = SafeText(row.ActionType, "Updated");
            pdfRow.Cells[3].Value = SafeText(row.FieldName, "—");
            pdfRow.Cells[4].Value = BuildAuditChangeSummary(row.Remarks, row.OldValue, row.NewValue);
            pdfRow.Cells[5].Value = SafeText(row.OldValue, "—");
            pdfRow.Cells[6].Value = SafeText(row.NewValue, "—");

            foreach (PdfGridCell cell in pdfRow.Cells)
            {
                cell.Style.Font = bodyFont;
                cell.Style.TextBrush = darkBrush;
                cell.Style.Borders.All = new PdfPen(new PdfColor(226, 232, 240), 0.5f);
            }
        }

        grid.Columns[0].Width = 82;
        grid.Columns[1].Width = 72;
        grid.Columns[2].Width = 76;
        grid.Columns[3].Width = 84;
        grid.Columns[4].Width = 218;
        grid.Columns[5].Width = 82;
        grid.Columns[6].Width = 82;

        grid.Draw(
            graphics,
            new RectangleF(0, tableTop + 46, pageWidth, clientSize.Height - tableTop - 70));

        using var stream = new MemoryStream();
        document.Save(stream);

        return stream.ToArray();
    }
    private static void DrawPdfMetricCard(
    PdfGraphics graphics,
    string label,
    string value,
    string caption,
    float x,
    float y,
    float width,
    float height,
    PdfColor themeColor,
    PdfColor themeLightColor,
    PdfPen borderPen,
    PdfFont labelFont,
    PdfFont valueFont,
    PdfFont captionFont)
    {
        var whiteBrush = PdfBrushes.White;
        var darkBrush = new PdfSolidBrush(new PdfColor(15, 23, 42));
        var mutedBrush = new PdfSolidBrush(new PdfColor(71, 85, 105));
        var themeBrush = new PdfSolidBrush(themeColor);
        var lightBrush = new PdfSolidBrush(themeLightColor);

        graphics.DrawRectangle(whiteBrush, new RectangleF(x, y, width, height));
        graphics.DrawRectangle(borderPen, new RectangleF(x, y, width, height));

        graphics.DrawRectangle(lightBrush, new RectangleF(x + 10, y + 12, 24, 24));
        graphics.DrawRectangle(themeBrush, new RectangleF(x + 18, y + 20, 8, 8));

        graphics.DrawString(
            label,
            labelFont,
            mutedBrush,
            new PointF(x + 44, y + 10));

        graphics.DrawString(
            value,
            valueFont,
            darkBrush,
            new PointF(x + 44, y + 24));

        graphics.DrawString(
            caption,
            captionFont,
            mutedBrush,
            new PointF(x + 44, y + 40));
    }

    private static void DrawPdfBadge(
        PdfGraphics graphics,
        string text,
        float x,
        float y,
        float width,
        float height,
        PdfColor backgroundColor,
        PdfBrush textBrush,
        PdfFont font)
    {
        var backgroundBrush = new PdfSolidBrush(backgroundColor);

        graphics.DrawRectangle(
            backgroundBrush,
            new RectangleF(x, y, width, height));

        graphics.DrawString(
            text,
            font,
            textBrush,
            new RectangleF(x, y + 6, width, height),
            new PdfStringFormat
            {
                Alignment = PdfTextAlignment.Center
            });
    }

    private static string BuildAuditPdfDateRangeText(IReadOnlyList<MilestoneHistoryModel> rows)
    {
        if (!rows.Any())
            return "—";

        var start = rows.Min(item => item.PerformedAtUtc);
        var end = rows.Max(item => item.PerformedAtUtc);

        if (start.Date == end.Date)
            return start.ToString("dd MMM yyyy", CultureInfo.InvariantCulture);

        return $"{start:dd MMM} - {end:dd MMM}";
    }
    private string BuildAuditPdfFilterSummary()
    {
        var filters = new List<string>();

        if (!string.IsNullOrWhiteSpace(_auditSearchText))
            filters.Add($"Search: {_auditSearchText}");

        if (_auditStartDate.HasValue || _auditEndDate.HasValue)
            filters.Add($"Date: {GetAuditDateRangeLabel()}");

        if (!string.Equals(_auditActivityType, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase))
            filters.Add($"Activity: {_auditActivityType}");

        if (!string.Equals(_auditActor, AuditFilterAllValue, StringComparison.OrdinalIgnoreCase))
            filters.Add($"Actor: {_auditActor}");

        return filters.Count == 0
            ? "None"
            : string.Join(" | ", filters);
    }
    private sealed record AuditFilterOption(string Text, string Value);
    private static string GetLinkTypeProfessionalClass(string? linkType)
    {
        if (linkType?.Equals(MilestoneTaskLinkTypes.Required, StringComparison.OrdinalIgnoreCase) == true)
            return "linked-type-pill required";

        if (linkType?.Equals(MilestoneTaskLinkTypes.Supporting, StringComparison.OrdinalIgnoreCase) == true)
            return "linked-type-pill supporting";

        return "linked-type-pill optional";
    }

    private static string GetAuditActionProfessionalClass(string? actionType)
    {
        actionType ??= string.Empty;

        if (actionType.Contains("removed", StringComparison.OrdinalIgnoreCase) ||
            actionType.Contains("remove", StringComparison.OrdinalIgnoreCase))
            return "audit-action-pill removed";

        if (actionType.Contains("linked", StringComparison.OrdinalIgnoreCase) ||
            actionType.Contains("link", StringComparison.OrdinalIgnoreCase))
            return "audit-action-pill linked";

        if (actionType.Contains("created", StringComparison.OrdinalIgnoreCase))
            return "audit-action-pill created";

        if (actionType.Contains("approved", StringComparison.OrdinalIgnoreCase))
            return "audit-action-pill approved";

        if (actionType.Contains("updated", StringComparison.OrdinalIgnoreCase))
            return "audit-action-pill updated";

        return "audit-action-pill default";
    }

    private static string GetAuditActorInitials(string? actor)
    {
        if (string.IsNullOrWhiteSpace(actor))
            return "S";

        var parts = actor.Trim()
            .Split(' ', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries);

        if (parts.Length == 1)
            return parts[0].Length >= 2
                ? parts[0][..2].ToUpperInvariant()
                : parts[0].ToUpperInvariant();

        return $"{parts[0][0]}{parts[^1][0]}".ToUpperInvariant();
    }

    private static string BuildAuditChangeSummary(object? remarks, object? oldValue, object? newValue)
    {
        var summary = Convert.ToString(remarks, CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(summary))
            return summary;

        var oldText = Convert.ToString(oldValue, CultureInfo.InvariantCulture);
        var newText = Convert.ToString(newValue, CultureInfo.InvariantCulture);

        if (!string.IsNullOrWhiteSpace(oldText) || !string.IsNullOrWhiteSpace(newText))
            return $"{oldText} → {newText}";

        return "No change summary recorded.";
    }
    private sealed record ReferenceTimelineComparisonRow(
        string Label,
        string CssClass,
        IReadOnlyList<string> Values);

    private sealed record ReferenceInfoRow(
        string Title,
        string Meta,
        string Value,
        string CssClass);
    private sealed class MilestoneFormModel
    {
        public bool IsEditMode { get; set; }

        public string ProjectId { get; set; } = string.Empty;
        public string MilestoneCode { get; set; } = string.Empty;
        public string MilestoneName { get; set; } = string.Empty;
        public string? Description { get; set; }

        public DateTime? PlannedStartDate { get; set; }
        public DateTime? PlannedFinishDate { get; set; }
        public DateTime? BaselineFinishDate { get; set; }

        public string Priority { get; set; } = MilestonePriorities.Medium;
        public string Status { get; set; } = MilestoneStatuses.NotStarted;

        public int? OwnerResourceId { get; set; }

        public string CompletionPolicy { get; set; } = MilestoneCompletionPolicies.RequireLinkedTasksComplete;
    }

    private sealed class AvailableTaskLinkRow
    {
        public bool IsSelected { get; set; }

        public string TaskId { get; set; } = string.Empty;
        public string? ParentTaskId { get; set; }
        public string TaskName { get; set; } = string.Empty;

        public string Status { get; set; } = string.Empty;

        public decimal Progress { get; set; }
        public decimal ProjectProgress { get; set; }
        public decimal Work { get; set; }

        public DateTime? StartDate { get; set; }
        public DateTime? EndDate { get; set; }

        public int? ResourceId { get; set; }
        public string? ResourceName { get; set; }

        public string LinkType { get; set; } = MilestoneTaskLinkTypes.Required;
        public decimal Weight { get; set; } = 1.00m;
        public bool ContributesProgress { get; set; } = true;
    }

    private sealed class MilestoneProgressHistoryRow
    {
        public string TaskId { get; set; } = string.Empty;
        public string TaskName { get; set; } = string.Empty;
        public string Status { get; set; } = string.Empty;

        public decimal Progress { get; set; }
        public decimal ProjectProgress { get; set; }
        public decimal Work { get; set; }

        public DateTime Timestamp { get; set; }

        public string? ResourceName { get; set; }
    }
    private static byte ToPdfByte(int value)
    {
        return (byte)Math.Clamp(value, 0, 255);
    }

    private static byte ToPdfByte(float value)
    {
        return (byte)Math.Clamp((int)Math.Round(value), 0, 255);
    }
    private sealed record MilestoneTabItem(string Key, string Label);

    private sealed record CompletionPolicyOption(string Text, string Value);
    private async Task ShowSuccessAsync(string message)
    {
        if (ToastObj is null)
        {
            await JS.InvokeVoidAsync("alert", message);
            return;
        }

        await ToastObj.ShowAsync(new ToastModel
        {
            Title = "Milestone",
            Content = message,
            CssClass = "e-toast-success",
            Icon = "e-success toast-icons"
        });
    }
    private sealed record TimelineNode(
        string ShortLabel,
        string Label,
        string DateText,
        string Description,
        bool IsComplete);

    private sealed record CompletionChecklistItem(
        string Title,
        string Description,
        bool IsPassed);

    private sealed record ImpactReviewItem(
        string Title,
        string Description,
        string Badge,
        string BadgeClass,
        string IconClass,
        string Icon);

    private static class MilestoneTabKeys
    {
        public const string Overview = "Overview";
        public const string DeliveryTimeline = "DeliveryTimeline";
        public const string TaskBreakdown = "TaskBreakdown";
        public const string LinkedTasks = "LinkedTasks";
        public const string ProgressHistory = "ProgressHistory";
        public const string AuditTrail = "AuditTrail";
    }
}