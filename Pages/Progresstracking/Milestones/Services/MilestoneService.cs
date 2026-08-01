using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Progresstracking.Milestones.Dtos;
using SmartHouse.Pages.Progresstracking.Milestones.Interfaces;
using SmartHouse.Pages.Progresstracking.Milestones.Models;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using System.Globalization;
using static SmartHouse.Pages.Progresstracking.Milestones.Constants.MilestoneConstants;

namespace SmartHouse.Pages.Progresstracking.Milestones.Services;

public class MilestoneService : IMilestoneService
{
    private readonly IMilestoneRepository _repository;
    private readonly IProjectContextService _projectContextService;
    private readonly ICurrentUserService _currentUserService;

    public MilestoneService(
        IMilestoneRepository repository,
        IProjectContextService projectContextService,
        ICurrentUserService currentUserService)
    {
        _repository = repository ?? throw new ArgumentNullException(nameof(repository));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
    }
    private async Task<string> GetRequiredCurrentUserIdAsync(CancellationToken cancellationToken)
    {
        var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

        if (!currentUser.IsAuthenticated ||
            !currentUser.HasUser ||
            string.IsNullOrWhiteSpace(currentUser.UserId))
        {
            throw new UnauthorizedAccessException("The current user is not authenticated.");
        }

        return currentUser.UserId.Trim();
    }

    public async Task<MilestoneControlCenterModel> GetControlCenterAsync(
        string? selectedMilestoneCode = null,
        CancellationToken cancellationToken = default)
    {
        var projectScope = await ResolveProjectScopeAsync(cancellationToken);

        if (!projectScope.HasProject)
            return new MilestoneControlCenterModel();

        var dashboard = await _repository.GetDashboardAsync(
            projectScope.ProjectId,
            projectScope.IncludeAllProjects,
            cancellationToken);

        var milestones = await _repository.GetMilestonesAsync(
            projectScope.ProjectId,
            projectScope.IncludeAllProjects,
            cancellationToken);

        var milestoneList = milestones.ToList();

        ProjectMilestoneModel? selectedMilestone = null;

        if (!string.IsNullOrWhiteSpace(selectedMilestoneCode))
        {
            selectedMilestone = milestoneList.FirstOrDefault(m =>
                m.MilestoneCode.Equals(selectedMilestoneCode.Trim(), StringComparison.OrdinalIgnoreCase));
        }

        selectedMilestone ??= milestoneList.FirstOrDefault();

        var selectedMilestoneTasks = new List<MilestoneTaskModel>();
        var selectedMilestoneHistory = new List<MilestoneHistoryModel>();

        if (selectedMilestone is not null)
        {
            selectedMilestoneTasks = (await _repository.GetMilestoneTasksAsync(
                selectedMilestone.ProjectId,
                selectedMilestone.MilestoneCode,
                cancellationToken)).ToList();

            selectedMilestoneHistory = (await _repository.GetMilestoneHistoryAsync(
                selectedMilestone.ProjectId,
                selectedMilestone.MilestoneCode,
                cancellationToken)).ToList();
        }

        return new MilestoneControlCenterModel
        {
            Dashboard = dashboard,
            Milestones = milestoneList,
            SelectedMilestone = selectedMilestone,
            SelectedMilestoneTasks = selectedMilestoneTasks,
            SelectedMilestoneHistory = selectedMilestoneHistory
        };
    }

    public Task<ProjectMilestoneModel?> GetMilestoneAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = RequireValue(projectId, nameof(projectId));
        milestoneCode = RequireValue(milestoneCode, nameof(milestoneCode));

        return _repository.GetMilestoneAsync(projectId, milestoneCode, cancellationToken);
    }

    public Task<IReadOnlyList<MilestoneTaskModel>> GetMilestoneTasksAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = RequireValue(projectId, nameof(projectId));
        milestoneCode = RequireValue(milestoneCode, nameof(milestoneCode));

        return _repository.GetMilestoneTasksAsync(projectId, milestoneCode, cancellationToken);
    }

    public Task<IReadOnlyList<MilestoneHistoryModel>> GetMilestoneHistoryAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = RequireValue(projectId, nameof(projectId));
        milestoneCode = RequireValue(milestoneCode, nameof(milestoneCode));

        return _repository.GetMilestoneHistoryAsync(projectId, milestoneCode, cancellationToken);
    }

    public async Task<MilestoneOperationResult> CreateMilestoneAsync(
        CreateMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone request is required.");

        var projectResult = await ResolveCommandProjectIdAsync(request.ProjectId, cancellationToken);
        if (!projectResult.Success)
            return MilestoneOperationResult.Fail(projectResult.Message);

        request.ProjectId = projectResult.ProjectId;
        request.MilestoneName = NormalizeText(request.MilestoneName);
        request.Description = NormalizeNullableText(request.Description);
        request.Priority = NormalizePriority(request.Priority);
        request.CompletionPolicy = NormalizeCompletionPolicy(request.CompletionPolicy);
        request.CreatedByUserId = await GetRequiredCurrentUserIdAsync(cancellationToken);
        var validation = ValidateCreateRequest(request);
        if (!validation.Success)
            return validation;

        var milestoneCode = await _repository.GenerateNextMilestoneCodeAsync(
            request.ProjectId,
            cancellationToken);

        var affectedRows = await _repository.CreateMilestoneAsync(
            request,
            milestoneCode,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("Milestone was not created. Please try again.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = request.ProjectId,
            MilestoneCode = milestoneCode,
            ActionType = MilestoneHistoryActions.Created,
            NewStatus = MilestoneStatuses.NotStarted,
            FieldName = "Milestone",
            NewValue = request.MilestoneName,
            Remarks = "Milestone created.",
            PerformedByUserId = request.CreatedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            request.ProjectId,
            milestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Milestone created successfully.",
            milestoneCode);
    }

    public async Task<MilestoneOperationResult> UpdateMilestoneAsync(
        UpdateMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Milestone update request is required.");

        request.ProjectId = NormalizeText(request.ProjectId);
        request.MilestoneCode = NormalizeText(request.MilestoneCode);
        request.MilestoneName = NormalizeText(request.MilestoneName);
        request.Description = NormalizeNullableText(request.Description);
        request.Priority = NormalizePriority(request.Priority);
        request.Status = NormalizeStatus(request.Status);
        request.CompletionPolicy = NormalizeCompletionPolicy(request.CompletionPolicy);
        request.ModifiedByUserId = await GetRequiredCurrentUserIdAsync(cancellationToken);
        var validation = ValidateUpdateRequest(request);
        if (!validation.Success)
            return validation;

        var existingMilestone = await _repository.GetMilestoneAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        if (existingMilestone is null)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        if (existingMilestone.IsLocked)
            return MilestoneOperationResult.Fail("This milestone is locked and cannot be updated.");

        if (existingMilestone.IsCompleted)
            return MilestoneOperationResult.Fail("Completed milestones cannot be edited. Reopen the milestone first.");

        var affectedRows = await _repository.UpdateMilestoneAsync(
            request,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("No milestone changes were saved.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = request.ProjectId,
            MilestoneCode = request.MilestoneCode,
            ActionType = MilestoneHistoryActions.Updated,
            OldStatus = existingMilestone.Status,
            NewStatus = request.Status,
            FieldName = "Milestone",
            OldValue = existingMilestone.MilestoneName,
            NewValue = request.MilestoneName,
            Remarks = "Milestone details updated.",
            PerformedByUserId = request.ModifiedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Milestone updated successfully.",
            request.MilestoneCode);
    }

    public async Task<MilestoneOperationResult> LinkTaskAsync(
        LinkMilestoneTaskRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Task link request is required.");

        request.ProjectId = NormalizeText(request.ProjectId);
        request.MilestoneCode = NormalizeText(request.MilestoneCode);
        request.TaskId = NormalizeText(request.TaskId);
        request.ParentTaskId = NormalizeNullableText(request.ParentTaskId);
        request.LinkType = NormalizeLinkType(request.LinkType);
        request.Weight = ClampDecimal(request.Weight, 0.01m, 100m);
        request.LinkedByUserId = await GetRequiredCurrentUserIdAsync(cancellationToken);
        var validation = ValidateLinkTaskRequest(request);
        if (!validation.Success)
            return validation;

        var milestone = await _repository.GetMilestoneAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        if (milestone is null)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("You cannot link tasks to a completed milestone. Reopen it first.");

        var taskExists = await _repository.TaskExistsAsync(
            request.ProjectId,
            request.TaskId,
            cancellationToken);

        if (!taskExists)
            return MilestoneOperationResult.Fail("The selected task does not exist in this project.");

        var alreadyLinked = await _repository.IsTaskLinkedAsync(
            request.ProjectId,
            request.MilestoneCode,
            request.TaskId,
            cancellationToken);

        if (alreadyLinked)
            return MilestoneOperationResult.Fail("This task is already linked to the selected milestone.");

        var affectedRows = await _repository.LinkTaskAsync(
            request,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("Task was not linked to milestone.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = request.ProjectId,
            MilestoneCode = request.MilestoneCode,
            ActionType = MilestoneHistoryActions.TaskLinked,
            FieldName = "Task",
            NewValue = request.TaskId,
            Remarks = $"Task linked as {request.LinkType}.",
            PerformedByUserId = request.LinkedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Task linked to milestone successfully.",
            request.MilestoneCode);
    }

    public async Task<MilestoneOperationResult> RemoveLinkedTaskAsync(
        string projectId,
        string milestoneCode,
        string taskId,
        string removedByUserId,
        string removalReason,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeText(projectId);
        milestoneCode = NormalizeText(milestoneCode);
        taskId = NormalizeText(taskId);
        removedByUserId = await GetRequiredCurrentUserIdAsync(cancellationToken);
        removalReason = NormalizeText(removalReason);

        if (string.IsNullOrWhiteSpace(projectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(milestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        if (string.IsNullOrWhiteSpace(taskId))
            return MilestoneOperationResult.Fail("Task is required.");

        if (string.IsNullOrWhiteSpace(removedByUserId))
            return MilestoneOperationResult.Fail("User is required.");

        if (string.IsNullOrWhiteSpace(removalReason))
            return MilestoneOperationResult.Fail("Removal reason is required.");

        var milestone = await _repository.GetMilestoneAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (milestone is null)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("You cannot remove tasks from a completed milestone. Reopen it first.");

        var affectedRows = await _repository.RemoveLinkedTaskAsync(
            projectId,
            milestoneCode,
            taskId,
            removedByUserId,
            removalReason,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("Task was not removed from milestone.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = projectId,
            MilestoneCode = milestoneCode,
            ActionType = MilestoneHistoryActions.TaskRemoved,
            FieldName = "Task",
            OldValue = taskId,
            Remarks = removalReason,
            PerformedByUserId = removedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Task removed from milestone successfully.",
            milestoneCode);
    }

    public async Task<MilestoneOperationResult> CompleteMilestoneAsync(
        CompleteMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Complete milestone request is required.");

        request.ProjectId = NormalizeText(request.ProjectId);
        request.MilestoneCode = NormalizeText(request.MilestoneCode);
        request.CompletedByUserId = NormalizeText(request.CompletedByUserId);
        request.CompletionRemarks = NormalizeNullableText(request.CompletionRemarks);

        if (string.IsNullOrWhiteSpace(request.ProjectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        if (string.IsNullOrWhiteSpace(request.CompletedByUserId))
            return MilestoneOperationResult.Fail("User is required.");

        var milestone = await _repository.GetMilestoneAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        if (milestone is null)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        if (milestone.IsCompleted)
            return MilestoneOperationResult.Fail("Milestone is already completed.");

        var linkedTasks = await _repository.GetMilestoneTasksAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        var activeLinkedTasks = linkedTasks
            .Where(t => t.IsActive)
            .ToList();

        if (activeLinkedTasks.Count == 0)
            return MilestoneOperationResult.Fail("A milestone must have at least one linked task before it can be completed.");

        var incompleteTasks = activeLinkedTasks
            .Where(t => !t.IsCompleted)
            .ToList();

        var requiresLinkedTasksComplete = milestone.CompletionPolicy.Equals(
            MilestoneCompletionPolicies.RequireLinkedTasksComplete,
            StringComparison.OrdinalIgnoreCase);

        if (incompleteTasks.Count > 0 && requiresLinkedTasksComplete && !request.ForceCompleteWithJustification)
        {
            return MilestoneOperationResult.Fail(
                $"This milestone has {incompleteTasks.Count} incomplete linked task(s). Complete the tasks first or use justified completion.");
        }

        if (incompleteTasks.Count > 0 &&
            request.ForceCompleteWithJustification &&
            string.IsNullOrWhiteSpace(request.CompletionRemarks))
        {
            return MilestoneOperationResult.Fail(
                "Completion remarks are required when completing a milestone with incomplete tasks.");
        }

        var affectedRows = await _repository.CompleteMilestoneAsync(
            request,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("Milestone was not completed.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = request.ProjectId,
            MilestoneCode = request.MilestoneCode,
            ActionType = MilestoneHistoryActions.Completed,
            OldStatus = milestone.Status,
            NewStatus = MilestoneStatuses.Completed,
            FieldName = "Status",
            OldValue = milestone.Status,
            NewValue = MilestoneStatuses.Completed,
            Remarks = request.CompletionRemarks ?? "Milestone completed.",
            PerformedByUserId = request.CompletedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Milestone completed successfully.",
            request.MilestoneCode);
    }

    public async Task<MilestoneOperationResult> ReopenMilestoneAsync(
        ReopenMilestoneRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return MilestoneOperationResult.Fail("Reopen milestone request is required.");

        request.ProjectId = NormalizeText(request.ProjectId);
        request.MilestoneCode = NormalizeText(request.MilestoneCode);
        request.ReopenedByUserId = await GetRequiredCurrentUserIdAsync(cancellationToken);
        request.ReopenReason = NormalizeText(request.ReopenReason);

        if (string.IsNullOrWhiteSpace(request.ProjectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        if (string.IsNullOrWhiteSpace(request.ReopenedByUserId))
            return MilestoneOperationResult.Fail("User is required.");

        if (string.IsNullOrWhiteSpace(request.ReopenReason))
            return MilestoneOperationResult.Fail("Reopen reason is required.");

        var milestone = await _repository.GetMilestoneAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        if (milestone is null)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        if (!milestone.IsCompleted)
            return MilestoneOperationResult.Fail("Only completed milestones can be reopened.");

        var affectedRows = await _repository.ReopenMilestoneAsync(
            request,
            cancellationToken);

        if (affectedRows <= 0)
            return MilestoneOperationResult.Fail("Milestone was not reopened.");

        await _repository.InsertHistoryAsync(new MilestoneHistoryModel
        {
            ProjectId = request.ProjectId,
            MilestoneCode = request.MilestoneCode,
            ActionType = MilestoneHistoryActions.Reopened,
            OldStatus = milestone.Status,
            NewStatus = MilestoneStatuses.Reopened,
            FieldName = "Status",
            OldValue = milestone.Status,
            NewValue = MilestoneStatuses.Reopened,
            Remarks = request.ReopenReason,
            PerformedByUserId = request.ReopenedByUserId
        }, cancellationToken);

        await _repository.RefreshMilestoneComputedValuesAsync(
            request.ProjectId,
            request.MilestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Milestone reopened successfully.",
            request.MilestoneCode);
    }
    public async Task<IReadOnlyList<AvailableMilestoneTaskModel>> GetAvailableTasksForMilestoneAsync(
    string projectId,
    string milestoneCode,
    CancellationToken cancellationToken = default)
    {
        projectId = RequireValue(projectId, nameof(projectId));
        milestoneCode = RequireValue(milestoneCode, nameof(milestoneCode));

        return await _repository.GetAvailableTasksForMilestoneAsync(
            projectId,
            milestoneCode,
            cancellationToken);
    }
    public async Task<MilestoneOperationResult> RefreshMilestoneHealthAsync(
        string projectId,
        string milestoneCode,
        CancellationToken cancellationToken = default)
    {
        projectId = NormalizeText(projectId);
        milestoneCode = NormalizeText(milestoneCode);

        if (string.IsNullOrWhiteSpace(projectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(milestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        var milestoneExists = await _repository.MilestoneExistsAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        if (!milestoneExists)
            return MilestoneOperationResult.Fail("Milestone was not found.");

        await _repository.RefreshMilestoneComputedValuesAsync(
            projectId,
            milestoneCode,
            cancellationToken);

        return MilestoneOperationResult.Ok(
            "Milestone health refreshed successfully.",
            milestoneCode);
    }

    private static MilestoneOperationResult ValidateCreateRequest(CreateMilestoneRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ProjectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneName))
            return MilestoneOperationResult.Fail("Milestone name is required.");

        if (request.MilestoneName.Length > 150)
            return MilestoneOperationResult.Fail("Milestone name cannot exceed 150 characters.");

        if (string.IsNullOrWhiteSpace(request.CreatedByUserId))
            return MilestoneOperationResult.Fail("Created by user is required.");

        var dateValidation = ValidateMilestoneDates(
            request.PlannedStartDate,
            request.PlannedFinishDate,
            request.BaselineFinishDate);

        if (!dateValidation.Success)
            return dateValidation;

        return MilestoneOperationResult.Ok("Validation passed.");
    }

    private static MilestoneOperationResult ValidateUpdateRequest(UpdateMilestoneRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ProjectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneName))
            return MilestoneOperationResult.Fail("Milestone name is required.");

        if (request.MilestoneName.Length > 150)
            return MilestoneOperationResult.Fail("Milestone name cannot exceed 150 characters.");

        if (string.IsNullOrWhiteSpace(request.ModifiedByUserId))
            return MilestoneOperationResult.Fail("Modified by user is required.");

        var dateValidation = ValidateMilestoneDates(
            request.PlannedStartDate,
            request.PlannedFinishDate,
            request.BaselineFinishDate);

        if (!dateValidation.Success)
            return dateValidation;

        return MilestoneOperationResult.Ok("Validation passed.");
    }

    private static MilestoneOperationResult ValidateLinkTaskRequest(LinkMilestoneTaskRequest request)
    {
        if (string.IsNullOrWhiteSpace(request.ProjectId))
            return MilestoneOperationResult.Fail("Project is required.");

        if (string.IsNullOrWhiteSpace(request.MilestoneCode))
            return MilestoneOperationResult.Fail("Milestone is required.");

        if (string.IsNullOrWhiteSpace(request.TaskId))
            return MilestoneOperationResult.Fail("Task is required.");

        if (string.IsNullOrWhiteSpace(request.LinkedByUserId))
            return MilestoneOperationResult.Fail("Linked by user is required.");

        if (request.Weight <= 0)
            return MilestoneOperationResult.Fail("Task contribution weight must be greater than zero.");

        return MilestoneOperationResult.Ok("Validation passed.");
    }

    private static MilestoneOperationResult ValidateMilestoneDates(
        DateTime? plannedStartDate,
        DateTime? plannedFinishDate,
        DateTime? baselineFinishDate)
    {
        if (plannedStartDate.HasValue &&
            plannedFinishDate.HasValue &&
            plannedStartDate.Value.Date > plannedFinishDate.Value.Date)
        {
            return MilestoneOperationResult.Fail(
                "Planned start date cannot be later than planned finish date.");
        }

        if (baselineFinishDate.HasValue &&
            plannedStartDate.HasValue &&
            baselineFinishDate.Value.Date < plannedStartDate.Value.Date)
        {
            return MilestoneOperationResult.Fail(
                "Baseline finish date cannot be earlier than planned start date.");
        }

        return MilestoneOperationResult.Ok("Validation passed.");
    }

    private async Task<ProjectScopeResult> ResolveProjectScopeAsync(
        CancellationToken cancellationToken)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
        {
            return ProjectScopeResult.NoProject(
                "No active project context was found.");
        }

        if (projectContext.IsAllProjects)
        {
            return ProjectScopeResult.AllProjects();
        }

        var projectId = Convert.ToString(
            projectContext.ProjectId,
            CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(projectId))
        {
            return ProjectScopeResult.NoProject(
                "The active project context does not contain a valid project id.");
        }

        return ProjectScopeResult.SingleProject(projectId);
    }

    private async Task<CommandProjectResult> ResolveCommandProjectIdAsync(
        string? requestProjectId,
        CancellationToken cancellationToken)
    {
        requestProjectId = NormalizeNullableText(requestProjectId);

        if (!string.IsNullOrWhiteSpace(requestProjectId))
        {
            return CommandProjectResult.Ok(requestProjectId);
        }

        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
        {
            return CommandProjectResult.Fail(
                "No active project context was found. Select a project before creating a milestone.");
        }

        if (projectContext.IsAllProjects)
        {
            return CommandProjectResult.Fail(
                "Milestones can only be created or changed under one selected project. Please select a specific project.");
        }

        var projectId = Convert.ToString(
            projectContext.ProjectId,
            CultureInfo.InvariantCulture);

        if (string.IsNullOrWhiteSpace(projectId))
        {
            return CommandProjectResult.Fail(
                "The selected project context is invalid.");
        }

        return CommandProjectResult.Ok(projectId);
    }

    private static string NormalizeStatus(string? status)
    {
        status = NormalizeText(status);

        if (string.IsNullOrWhiteSpace(status))
            return MilestoneStatuses.NotStarted;

        return MilestoneStatuses.ValidStatuses.Contains(status)
            ? status
            : MilestoneStatuses.NotStarted;
    }

    private static string NormalizePriority(string? priority)
    {
        priority = NormalizeText(priority);

        if (string.IsNullOrWhiteSpace(priority))
            return MilestonePriorities.Medium;

        return MilestonePriorities.ValidPriorities.Contains(priority)
            ? priority
            : MilestonePriorities.Medium;
    }

    private static string NormalizeCompletionPolicy(string? completionPolicy)
    {
        completionPolicy = NormalizeText(completionPolicy);

        if (completionPolicy.Equals(
            MilestoneCompletionPolicies.AllowWithJustification,
            StringComparison.OrdinalIgnoreCase))
        {
            return MilestoneCompletionPolicies.AllowWithJustification;
        }

        return MilestoneCompletionPolicies.RequireLinkedTasksComplete;
    }

    private static string NormalizeLinkType(string? linkType)
    {
        linkType = NormalizeText(linkType);

        if (linkType.Equals(MilestoneTaskLinkTypes.Supporting, StringComparison.OrdinalIgnoreCase))
            return MilestoneTaskLinkTypes.Supporting;

        if (linkType.Equals(MilestoneTaskLinkTypes.Optional, StringComparison.OrdinalIgnoreCase))
            return MilestoneTaskLinkTypes.Optional;

        return MilestoneTaskLinkTypes.Required;
    }

    private static string RequireValue(string? value, string parameterName)
    {
        value = NormalizeText(value);

        if (string.IsNullOrWhiteSpace(value))
            throw new ArgumentException($"{parameterName} is required.", parameterName);

        return value;
    }

    private static string NormalizeText(string? value)
    {
        return value?.Trim() ?? string.Empty;
    }

    private static string? NormalizeNullableText(string? value)
    {
        value = value?.Trim();

        return string.IsNullOrWhiteSpace(value)
            ? null
            : value;
    }

    private static decimal ClampDecimal(decimal value, decimal min, decimal max)
    {
        if (value < min)
            return min;

        if (value > max)
            return max;

        return value;
    }

    private sealed class ProjectScopeResult
    {
        private ProjectScopeResult(
            bool hasProject,
            string? projectId,
            bool includeAllProjects,
            string message)
        {
            HasProject = hasProject;
            ProjectId = projectId;
            IncludeAllProjects = includeAllProjects;
            Message = message;
        }

        public bool HasProject { get; }
        public string? ProjectId { get; }
        public bool IncludeAllProjects { get; }
        public string Message { get; }

        public static ProjectScopeResult SingleProject(string projectId)
        {
            return new ProjectScopeResult(
                true,
                projectId,
                false,
                string.Empty);
        }

        public static ProjectScopeResult AllProjects()
        {
            return new ProjectScopeResult(
                true,
                null,
                true,
                string.Empty);
        }

        public static ProjectScopeResult NoProject(string message)
        {
            return new ProjectScopeResult(
                false,
                null,
                false,
                message);
        }
    }

    private sealed class CommandProjectResult
    {
        private CommandProjectResult(
            bool success,
            string projectId,
            string message)
        {
            Success = success;
            ProjectId = projectId;
            Message = message;
        }

        public bool Success { get; }
        public string ProjectId { get; }
        public string Message { get; }

        public static CommandProjectResult Ok(string projectId)
        {
            return new CommandProjectResult(
                true,
                projectId,
                string.Empty);
        }

        public static CommandProjectResult Fail(string message)
        {
            return new CommandProjectResult(
                false,
                string.Empty,
                message);
        }
    }
}