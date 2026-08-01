using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Authorization.Rights.Services;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Modules.Workflow.Model;

namespace SmartHouse.Modules.Execution.Services;

public sealed class TaskReopenQueryService : ITaskReopenQueryService
{
    private readonly ITaskReopenWorkflowRepository _workflowRepository;
    private readonly ITaskReopenApprovalQueryRepository _approvalRepository;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWorkflowService _workflowService;
    private readonly ILogger<TaskReopenQueryService> _logger;
    private const string TaskRightCode = "taskmanagement";

    private readonly PermissionHelper _permissionHelper;
    public TaskReopenQueryService(
        ITaskReopenWorkflowRepository workflowRepository,
        ITaskReopenApprovalQueryRepository approvalRepository,
        ICurrentUserService currentUserService,
        IWorkflowService workflowService, PermissionHelper permissionHelper,
        ILogger<TaskReopenQueryService> logger)
    {
        _workflowRepository = workflowRepository
            ?? throw new ArgumentNullException(nameof(workflowRepository));
        _approvalRepository = approvalRepository
            ?? throw new ArgumentNullException(nameof(approvalRepository));
        _currentUserService = currentUserService
            ?? throw new ArgumentNullException(nameof(currentUserService));
        _workflowService = workflowService
            ?? throw new ArgumentNullException(nameof(workflowService));
        _permissionHelper = permissionHelper
            ?? throw new ArgumentNullException(nameof(permissionHelper));
        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }
    private async Task EnsureCanViewAsync(CancellationToken cancellationToken)
    {
        var canView = await _permissionHelper.HasPermissionAsync(
            TaskRightCode,
            UserAccessRight.View,
            cancellationToken);

        if (!canView)
        {
            throw new UnauthorizedAccessException(
                "You do not have permission to view the task reopen approval workspace.");
        }
    }
    public async Task<IReadOnlyList<TaskReopenRequestRow>> GetPendingForCurrentApproverAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureCanViewAsync(cancellationToken);

        var user = await GetAuthenticatedUserAsync(cancellationToken);
        if (user is null)
            return Array.Empty<TaskReopenRequestRow>();

        var roleCode = await TryGetCurrentWorkflowRoleAsync();
        if (string.IsNullOrWhiteSpace(roleCode))
            return Array.Empty<TaskReopenRequestRow>();

        var rows = await _workflowRepository.QueryAsync(
            currentRoleCode: roleCode,
            requestedByUserId: null,
            cancellationToken);

        return await EnrichQueueRowsAsync(rows, cancellationToken);
    }

    public async Task<IReadOnlyList<TaskReopenRequestRow>> GetActionedByCurrentUserAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureCanViewAsync(cancellationToken);

        var user = await GetAuthenticatedUserAsync(cancellationToken);
        if (user is null)
            return Array.Empty<TaskReopenRequestRow>();

        var rows = await _workflowRepository.QueryActionedByUserAsync(
            user.UserId,
            user.AppCode,
            cancellationToken);

        return await EnrichQueueRowsAsync(rows, cancellationToken);
    }

    public async Task<IReadOnlyList<TaskReopenRequestRow>> GetMyRequestsAsync(
        CancellationToken cancellationToken = default)
    {
        await EnsureCanViewAsync(cancellationToken);

        var user = await GetAuthenticatedUserAsync(cancellationToken);
        if (user is null)
            return Array.Empty<TaskReopenRequestRow>();

        var rows = await _workflowRepository.QueryAsync(
            currentRoleCode: null,
            requestedByUserId: user.UserId,
            cancellationToken);

        return await EnrichQueueRowsAsync(rows, cancellationToken);
    }

    public Task<TaskReopenApprovalDetails?> GetApprovalDetailsAsync(
        string requestNo,
        CancellationToken cancellationToken = default) =>
        GetDetailsAsync(
            requestNo,
            historicalView: false,
            cancellationToken);

    public Task<TaskReopenApprovalDetails?> GetActionedRequestDetailsAsync(
        string requestNo,
        CancellationToken cancellationToken = default) =>
        GetDetailsAsync(
            requestNo,
            historicalView: true,
            cancellationToken);

    private async Task<TaskReopenApprovalDetails?> GetDetailsAsync(
        string requestNo,
        bool historicalView,
        CancellationToken cancellationToken)
    {
        await EnsureCanViewAsync(cancellationToken);

        if (string.IsNullOrWhiteSpace(requestNo))
            return null;

        var user = await GetAuthenticatedUserAsync(cancellationToken);
        if (user is null || !user.HasDatabase)
            return null;

        var currentRoleCode = await TryGetCurrentWorkflowRoleAsync();
        if (!historicalView && string.IsNullOrWhiteSpace(currentRoleCode))
            return null;

        var snapshot = historicalView
            ? await _approvalRepository.GetActionedSnapshotAsync(
                requestNo.Trim(),
                user.UserId,
                user.AppCode,
                user.DatabaseCode,
                cancellationToken)
            : await _approvalRepository.GetSnapshotAsync(
                requestNo.Trim(),
                currentRoleCode!,
                user.AppCode,
                user.DatabaseCode,
                cancellationToken);

        if (snapshot is null)
            return null;

        var workflow = await _workflowService.GetWorkflowByCodeAsync(
            snapshot.WorkflowCode);

        if (workflow is null || workflow.RoleLevels.Count == 0)
        {
            throw new InvalidOperationException(
                $"Workflow '{snapshot.WorkflowCode}' does not contain any configured approval roles.");
        }

        var roleLevels = workflow.RoleLevels
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (roleLevels.Length == 0)
        {
            throw new InvalidOperationException(
                $"Workflow '{snapshot.WorkflowCode}' does not contain any valid approval role codes.");
        }

        var currentRoleIndex = Array.FindIndex(
            roleLevels,
            role => string.Equals(
                role,
                snapshot.CurrentRoleCode,
                StringComparison.OrdinalIgnoreCase));

        if (!historicalView && currentRoleIndex < 0)
        {
            throw new InvalidOperationException(
                $"Current role '{snapshot.CurrentRoleCode}' is not part of workflow '{snapshot.WorkflowCode}'.");
        }

        var currentLevel = currentRoleIndex >= 0
            ? currentRoleIndex + 1
            : Math.Clamp(
                Math.Max(snapshot.ApprovalLevel, 1),
                1,
                roleLevels.Length);

        var nextRoleCode =
            string.Equals(
                snapshot.RequestStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase) &&
            currentRoleIndex >= 0 &&
            currentRoleIndex + 1 < roleLevels.Length
            ? roleLevels[currentRoleIndex + 1]
            : null;

        var roleDirectoryTask = _approvalRepository.GetRoleDirectoryAsync(
            roleLevels,
            cancellationToken);

        var workflowTrailTask = _approvalRepository.GetWorkflowTrailAsync(
            snapshot.RequestNo,
            user.AppCode,
            user.DatabaseCode,
            cancellationToken);

        var approverMembersTask = _approvalRepository.GetApproverMembersAsync(
            roleLevels,
            user.AppCode,
            user.DatabaseCode,
            cancellationToken);

        var assignedResourcesTask = _approvalRepository.GetAssignedResourcesAsync(
            snapshot.ProjectCode,
            snapshot.TaskId,
            cancellationToken);

        var executionAuditTask = _approvalRepository.GetExecutionAuditAsync(
            snapshot.ProjectCode,
            snapshot.TaskId,
            cancellationToken);

        await Task.WhenAll(
            roleDirectoryTask,
            workflowTrailTask,
            approverMembersTask,
            assignedResourcesTask,
            executionAuditTask);

        var roleDirectory = (await roleDirectoryTask)
            .GroupBy(role => role.RoleCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First().RoleName,
                StringComparer.OrdinalIgnoreCase);

        var trail = await workflowTrailTask;
        var approverMembers = await approverMembersTask;
        var assignedResources = await assignedResourcesTask;
        var executionAudit = await executionAuditTask;

        var effectiveCurrentRoleCode =
            !string.IsNullOrWhiteSpace(snapshot.CurrentRoleCode)
                ? snapshot.CurrentRoleCode.Trim()
                : roleLevels[currentLevel - 1];

        var currentRoleName = ResolveRoleName(
            effectiveCurrentRoleCode,
            string.IsNullOrWhiteSpace(snapshot.CurrentRoleName)
                ? effectiveCurrentRoleCode
                : snapshot.CurrentRoleName,
            roleDirectory);

        var nextRoleName = string.IsNullOrWhiteSpace(nextRoleCode)
            ? null
            : ResolveRoleName(nextRoleCode, nextRoleCode, roleDirectory);

        var workflowSteps = BuildWorkflowSteps(
            roleLevels,
            roleDirectory,
            trail,
            snapshot,
            currentLevel);

        var decisionTimeline = trail
            .OrderBy(item => item.ActionAtUtc ?? DateTime.MinValue)
            .ThenBy(item => item.AutoNumber)
            .Select(BuildDecisionTimelineItem)
            .ToArray();

        var progressReduction = Math.Max(
            0m,
            snapshot.PreviousProgress - snapshot.TargetProgress);

        decimal? estimatedScheduleImpactDays = null;
        if (snapshot.DurationDays > 0m && progressReduction > 0m)
        {
            estimatedScheduleImpactDays = decimal.Round(
                snapshot.DurationDays * (progressReduction / 100m),
                2,
                MidpointRounding.AwayFromZero);
        }

        var verificationEventCount = executionAudit.Count(item =>
            item.CommandCode.Contains(
                "Verification",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                item.CommandCode,
                "SubmitTaskForVerification",
                StringComparison.OrdinalIgnoreCase) ||
            string.Equals(
                item.NewState,
                "Completed",
                StringComparison.OrdinalIgnoreCase));

        var lastCompletionAtUtc = executionAudit
            .Where(item => string.Equals(
                item.NewState,
                "Completed",
                StringComparison.OrdinalIgnoreCase))
            .OrderByDescending(item => item.PerformedAtUtc)
            .Select(item => (DateTime?)item.PerformedAtUtc)
            .FirstOrDefault();

        var request = new TaskReopenRequestRow
        {
            RequestNo = snapshot.RequestNo,
            ProjectCode = snapshot.ProjectCode,
            TaskId = snapshot.TaskId,
            TaskName = snapshot.TaskName,
            RequestStatus = snapshot.RequestStatus,
            WorkflowCode = snapshot.WorkflowCode,
            CurrentRoleCode = effectiveCurrentRoleCode,
            CurrentRoleName = currentRoleName,
            CurrentLevel = currentLevel,
            TotalLevels = roleLevels.Length,
            NextRoleCode = nextRoleCode,
            NextRoleName = nextRoleName,
            SubmittedVersion = snapshot.SubmittedVersion,
            PreviousProgress = snapshot.PreviousProgress,
            TargetProgress = snapshot.TargetProgress,
            ReasonCode = snapshot.ReasonCode,
            Reason = snapshot.Reason,
            ImpactStatement = snapshot.ImpactStatement,
            RequestedByUserId = snapshot.RequestedByUserId,
            RequestedAtUtc = EnsureUtc(snapshot.RequestedAtUtc),
            ApprovalLevel = snapshot.ApprovalLevel
        };

        return new TaskReopenApprovalDetails
        {
            Request = request,
            WorkflowName = string.IsNullOrWhiteSpace(workflow.WorkflowName)
                ? workflow.WorkflowCode
                : workflow.WorkflowName.Trim(),
            CurrentLevel = currentLevel,
            TotalLevels = roleLevels.Length,
            CurrentRoleCode = effectiveCurrentRoleCode,
            CurrentRoleName = currentRoleName,
            NextRoleCode = nextRoleCode,
            NextRoleName = nextRoleName,
            IsFinalLevel = currentLevel == roleLevels.Length,
            CanCurrentUserAction = !historicalView &&
                string.Equals(
                    currentRoleCode,
                    snapshot.CurrentRoleCode,
                    StringComparison.OrdinalIgnoreCase) &&
                string.Equals(
                    snapshot.RequestStatus,
                    "Pending",
                    StringComparison.OrdinalIgnoreCase),
            RequestedByName = string.IsNullOrWhiteSpace(snapshot.RequestedByName)
                ? snapshot.RequestedByUserId
                : snapshot.RequestedByName,
            ExecutionState = snapshot.ExecutionState,
            ExecutionPhase = snapshot.ExecutionPhase,
            ExecutionVersion = snapshot.ExecutionVersion,
            TaskStartDate = NormalizeUtc(snapshot.TaskStartDate),
            TaskEndDate = NormalizeUtc(snapshot.TaskEndDate),
            DurationDays = snapshot.DurationDays,
            TaskWork = snapshot.TaskWork,
            ProgressReduction = progressReduction,
            EstimatedScheduleImpactDays = estimatedScheduleImpactDays,
            ReopenRequestCount = snapshot.ReopenRequestCount,
            VerificationEventCount = verificationEventCount,
            LastCompletionAtUtc = lastCompletionAtUtc,
            WorkflowSteps = workflowSteps,
            DecisionTimeline = decisionTimeline,
            CurrentRoleMembers = approverMembers
                .Where(member => string.Equals(
                    member.RoleCode,
                    effectiveCurrentRoleCode,
                    StringComparison.OrdinalIgnoreCase))
                .ToArray(),
            NextRoleMembers = string.IsNullOrWhiteSpace(nextRoleCode)
                ? Array.Empty<TaskReopenApproverMemberItem>()
                : approverMembers
                    .Where(member => string.Equals(
                        member.RoleCode,
                        nextRoleCode,
                        StringComparison.OrdinalIgnoreCase))
                    .ToArray(),
            AssignedResources = assignedResources,
            ExecutionAudit = executionAudit
        };
    }

    private async Task<IReadOnlyList<TaskReopenRequestRow>> EnrichQueueRowsAsync(
        IReadOnlyList<TaskReopenRequestRow> rows,
        CancellationToken cancellationToken)
    {
        if (rows.Count == 0)
            return rows;

        var workflowMap = new Dictionary<string, WorkflowDefinition>(
            StringComparer.OrdinalIgnoreCase);

        foreach (var workflowCode in rows
                     .Select(row => row.WorkflowCode)
                     .Where(code => !string.IsNullOrWhiteSpace(code))
                     .Distinct(StringComparer.OrdinalIgnoreCase))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var workflow = await _workflowService.GetWorkflowByCodeAsync(
                workflowCode);

            if (workflow is not null)
                workflowMap[workflowCode] = workflow;
        }

        var roleCodes = workflowMap.Values
            .SelectMany(workflow => workflow.RoleLevels)
            .Concat(rows.Select(row => row.CurrentRoleCode))
            .Where(role => !string.IsNullOrWhiteSpace(role))
            .Select(role => role.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        var roleDirectory = (await _approvalRepository.GetRoleDirectoryAsync(
                roleCodes,
                cancellationToken))
            .GroupBy(role => role.RoleCode, StringComparer.OrdinalIgnoreCase)
            .ToDictionary(
                group => group.Key,
                group => group.First().RoleName,
                StringComparer.OrdinalIgnoreCase);

        return rows.Select(row =>
        {
            workflowMap.TryGetValue(row.WorkflowCode, out var workflow);

            var levels = workflow?.RoleLevels
                .Where(role => !string.IsNullOrWhiteSpace(role))
                .Select(role => role.Trim())
                .Distinct(StringComparer.OrdinalIgnoreCase)
                .ToArray() ?? Array.Empty<string>();

            var currentIndex = Array.FindIndex(
                levels,
                role => string.Equals(
                    role,
                    row.CurrentRoleCode,
                    StringComparison.OrdinalIgnoreCase));

            var isPending = string.Equals(
                row.RequestStatus,
                "Pending",
                StringComparison.OrdinalIgnoreCase);

            var currentLevel = currentIndex >= 0
                ? currentIndex + 1
                : levels.Length == 0
                    ? Math.Max(1, row.ApprovalLevel)
                    : Math.Clamp(
                        isPending
                            ? row.ApprovalLevel + 1
                            : Math.Max(row.ApprovalLevel, 1),
                        1,
                        levels.Length);

            var effectiveCurrentRoleCode =
                !string.IsNullOrWhiteSpace(row.CurrentRoleCode)
                    ? row.CurrentRoleCode.Trim()
                    : levels.Length > 0
                        ? levels[currentLevel - 1]
                        : string.Empty;

            var nextRoleCode =
                isPending &&
                currentIndex >= 0 &&
                currentIndex + 1 < levels.Length
                ? levels[currentIndex + 1]
                : null;

            return row with
            {
                CurrentRoleName = ResolveRoleName(
                    effectiveCurrentRoleCode,
                    effectiveCurrentRoleCode,
                    roleDirectory),
                CurrentLevel = currentLevel,
                TotalLevels = levels.Length,
                NextRoleCode = nextRoleCode,
                NextRoleName = string.IsNullOrWhiteSpace(nextRoleCode)
                    ? null
                    : ResolveRoleName(
                        nextRoleCode,
                        nextRoleCode,
                        roleDirectory)
            };
        }).ToArray();
    }

    private static IReadOnlyList<TaskReopenWorkflowStepItem> BuildWorkflowSteps(
        IReadOnlyList<string> roleLevels,
        IReadOnlyDictionary<string, string> roleDirectory,
        IReadOnlyList<TaskReopenWorkflowTrailItem> trail,
        TaskReopenApprovalSnapshot snapshot,
        int currentLevel)
    {
        var steps = new List<TaskReopenWorkflowStepItem>(roleLevels.Count);

        for (var index = 0; index < roleLevels.Count; index++)
        {
            var level = index + 1;
            var roleCode = roleLevels[index];

            var decision = trail
                .Where(item => item.Level == level && item.ActionCode != "0")
                .OrderByDescending(item => item.ActionAtUtc ?? DateTime.MinValue)
                .ThenByDescending(item => item.AutoNumber)
                .FirstOrDefault();

            var status = ResolveStepStatus(
                level,
                currentLevel,
                snapshot.ApprovalLevel,
                decision?.ActionCode);

            steps.Add(new TaskReopenWorkflowStepItem
            {
                Level = level,
                RoleCode = roleCode,
                RoleName = ResolveRoleName(roleCode, roleCode, roleDirectory),
                Status = status,
                CssClass = status.ToLowerInvariant(),
                DecisionAction = decision is null
                    ? string.Empty
                    : ResolveActionText(decision.ActionCode),
                DecisionComment = decision?.Comment ?? string.Empty,
                DecidedByUserId = decision?.ActionedByUserId ?? string.Empty,
                DecidedByName = decision?.ActionedByName ?? string.Empty,
                DecidedAtUtc = decision?.ActionAtUtc,
                IsCurrent = level == currentLevel,
                IsFinal = level == roleLevels.Count
            });
        }

        return steps;
    }

    private static TaskReopenDecisionTimelineItem BuildDecisionTimelineItem(
        TaskReopenWorkflowTrailItem item)
    {
        var actionText = ResolveActionText(item.ActionCode);

        return new TaskReopenDecisionTimelineItem
        {
            Sequence = item.AutoNumber,
            Level = item.Level,
            ActionCode = item.ActionCode,
            ActionText = actionText,
            CssClass = actionText.ToLowerInvariant().Replace(' ', '-'),
            RoleCode = item.WorkflowRoleCode,
            RoleName = item.WorkflowRoleName,
            ActionedByUserId = item.ActionedByUserId,
            ActionedByName = item.ActionedByName,
            ActionAtUtc = item.ActionAtUtc,
            Comment = item.Comment
        };
    }

    private static string ResolveStepStatus(
        int level,
        int currentLevel,
        int completedApprovalLevel,
        string? actionCode)
    {
        return actionCode switch
        {
            "1" => "Approved",
            "2" => "Rejected",
            "3" => "Superseded",
            _ when level <= completedApprovalLevel => "Approved",
            _ when level == currentLevel => "Current",
            _ => "Pending"
        };
    }

    private static string ResolveActionText(string actionCode) => actionCode switch
    {
        "0" => "Submitted",
        "1" => "Approved",
        "2" => "Rejected",
        "3" => "Superseded",
        _ => "Recorded"
    };

    private static string ResolveRoleName(
        string roleCode,
        string fallback,
        IReadOnlyDictionary<string, string> roleDirectory)
    {
        return roleDirectory.TryGetValue(roleCode, out var roleName) &&
               !string.IsNullOrWhiteSpace(roleName)
            ? roleName.Trim()
            : fallback.Trim();
    }

    private async Task<CurrentUserContext?> GetAuthenticatedUserAsync(
        CancellationToken cancellationToken)
    {
        var user = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        return user.IsAuthenticated && user.HasUser
            ? user
            : null;
    }

    private async Task<string?> TryGetCurrentWorkflowRoleAsync()
    {
        try
        {
            var roleCode = await _workflowService
                .GetCurrentUserWorkflowRoleCodeAsync();

            return string.IsNullOrWhiteSpace(roleCode)
                ? null
                : roleCode.Trim();
        }
        catch (UnauthorizedAccessException)
        {
            return null;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogWarning(
                ex,
                "The current workflow role could not be resolved for the task reopen approval query.");

            return null;
        }
    }

    private static DateTime EnsureUtc(DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };

    private static DateTime? NormalizeUtc(DateTime? value)
    {
        return value.HasValue
            ? EnsureUtc(value.Value)
            : null;
    }
}
