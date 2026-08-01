using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Tasks.Dtos;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using SmartHouse.Pages.Shared.Models;

namespace SmartHouse.Pages.Projectinitialization.Tasks
{
    public sealed class TaskManagementService : ITaskManagementService
    {
        private const string TaskRightCode = "taskmanagement";

        private readonly TaskRepository _taskRepository;
        private readonly IProjectContextService _projectContextService;
        private readonly ICurrentUserService _currentUserService;
        private readonly IOnlineUserActionRightsService _rightsService;
        private readonly ILogger<TaskManagementService> _logger;

        public TaskManagementService(
            TaskRepository taskRepository,
            IProjectContextService projectContextService,
            ICurrentUserService currentUserService,
            IOnlineUserActionRightsService rightsService,
            ILogger<TaskManagementService> logger)
        {
            _taskRepository = taskRepository ?? throw new ArgumentNullException(nameof(taskRepository));
            _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<TaskAccessRights> GetCurrentUserRightsAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            return new TaskAccessRights
            {
                CanView = await _rightsService.HasPermissionAsync(
                    currentUser.UserId,
                    TaskRightCode,
                    UserAccessRight.View,
                    cancellationToken),

                CanCreate = await _rightsService.HasPermissionAsync(
                    currentUser.UserId,
                    TaskRightCode,
                    UserAccessRight.Create,
                    cancellationToken),

                CanUpdate = await _rightsService.HasPermissionAsync(
                    currentUser.UserId,
                    TaskRightCode,
                    UserAccessRight.Edit,
                    cancellationToken),

                CanDelete = await _rightsService.HasPermissionAsync(
                    currentUser.UserId,
                    TaskRightCode,
                    UserAccessRight.Delete,
                    cancellationToken)
            };
        }

        public async Task<IReadOnlyList<TaskModel>> GetTasksAsync(string? status = null,CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.View,
                "You do not have rights to view tasks.",
                cancellationToken);

            var rows = await _taskRepository.GetTasksAsync(status, cancellationToken);
            return rows.ToList();
        }

        public async Task<IReadOnlyList<TaskIDModel>> GetParentTaskOptionsAsync(
            string? excludingTaskId = null,
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureAnyRightAsync(
                currentUser.UserId,
                new[] { UserAccessRight.View, UserAccessRight.Create, UserAccessRight.Edit },
                "You do not have rights to load task options.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

            var allOptions = (await _taskRepository.GetTaskOptionsForProjectAsync(
                projectCode,
                cancellationToken)).ToList();

            var assignedTaskIds = await _taskRepository.GetAssignedTaskIdsAsync(
                projectCode,
                cancellationToken);

            var blockedTaskIds = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            if (!string.IsNullOrWhiteSpace(excludingTaskId))
            {
                blockedTaskIds.Add(excludingTaskId.Trim());

                var taskMap = allOptions
                    .Where(x => !string.IsNullOrWhiteSpace(x.ID))
                    .GroupBy(x => x.ParentID ?? string.Empty)
                    .ToDictionary(x => x.Key, x => x.ToList());

                CollectDescendants(
                    excludingTaskId.Trim(),
                    taskMap,
                    blockedTaskIds);
            }

            var filtered = allOptions
                .Where(x =>
                    !string.IsNullOrWhiteSpace(x.ID) &&
                    !blockedTaskIds.Contains(x.ID) &&
                    !assignedTaskIds.Contains(x.TaskIDNumeric))
                .ToList();

            filtered.Insert(0, new TaskIDModel
            {
                ID = string.Empty,
                Name = "None",
                ParentID = string.Empty
            });

            return filtered;
        }

        public async Task<string> GetNextTaskIdAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Create,
                "You do not have rights to create tasks.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

            return await _taskRepository.GetNextTaskIdAsync(
                projectCode,
                cancellationToken);
        }

        public async Task<string> CreateTaskAsync(
            NewtaskModel model,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(model);

            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Create,
                "You do not have rights to create tasks.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

            var taskId = await _taskRepository.GetNextTaskIdAsync(
                projectCode,
                cancellationToken);

            model.ID = taskId;

            ValidateCreateModel(model);

            model.BaselineDuration = CalculateDuration(
                model.BaselineStartDate,
                model.BaselineEndDate);

            await ValidateParentAsync(
                projectCode,
                taskId,
                model.ParentID,
                isNewTask: true,
                cancellationToken);

            model.predecessor = await ValidateAndNormalizePredecessorAsync(
                projectCode,
                taskId,
                model.predecessor,
                cancellationToken);

            var exists = await _taskRepository.TaskExistsAsync(
                projectCode,
                taskId,
                cancellationToken);

            if (exists)
                throw new InvalidOperationException("A task with the generated ID already exists. Please try again.");

            await _taskRepository.CreateTaskAsync(
                projectCode,
                taskId,
                model,
                cancellationToken);

            _logger.LogInformation(
                "Task created. ProjectCode: {ProjectCode}, TaskId: {TaskId}, UserId: {UserId}",
                projectCode,
                taskId,
                currentUser.UserId);

            return taskId;
        }

        public async Task UpdateTaskAsync(
            TaskModel model,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(model);

            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Edit,
                "You do not have rights to update tasks.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

            if (string.IsNullOrWhiteSpace(model.Id))
                throw new InvalidOperationException("Task ID is required.");

            var existing = await _taskRepository.GetTaskByIdAsync(
                projectCode,
                model.Id.Trim(),
                cancellationToken);

            if (existing is null)
                throw new InvalidOperationException("The selected task was not found in the current project.");

            ValidateUpdateModel(model);

            model.BaselineDuration = Convert.ToDecimal(CalculateDuration(
                model.BaselineStartDate,
                model.BaselineEndDate));

            await ValidateParentAsync(
                projectCode,
                model.Id,
                model.Parentid,
                isNewTask: false,
                cancellationToken);

            model.Predecessor = await ValidateAndNormalizePredecessorAsync(
                projectCode,
                model.Id,
                model.Predecessor,
                cancellationToken);

            await _taskRepository.UpdateTaskAsync(
                projectCode,
                model,
                cancellationToken);

            _logger.LogInformation(
                "Task updated. ProjectCode: {ProjectCode}, TaskId: {TaskId}, UserId: {UserId}",
                projectCode,
                model.Id,
                currentUser.UserId);
        }

        public async Task DeleteTaskAsync(
            string taskId,
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Delete,
                "You do not have rights to delete tasks.",
                cancellationToken);

            if (string.IsNullOrWhiteSpace(taskId))
                throw new InvalidOperationException("Task ID is required.");

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);

            var existing = await _taskRepository.GetTaskByIdAsync(
                projectCode,
                taskId.Trim(),
                cancellationToken);

            if (existing is null)
                throw new InvalidOperationException("The selected task was not found in the current project.");

            var hasChildren = await _taskRepository.HasChildrenAsync(
                projectCode,
                taskId.Trim(),
                cancellationToken);

            if (hasChildren)
                throw new InvalidOperationException("This task cannot be deleted because it has child tasks. Delete or move the child tasks first.");

            var hasAssignments = await _taskRepository.HasAssignmentsAsync(
                projectCode,
                taskId.Trim(),
                cancellationToken);

            if (hasAssignments)
                throw new InvalidOperationException("This task cannot be deleted because resources are assigned to it. Remove the assignments first.");

            var deleted = await _taskRepository.DeleteTaskAsync(
                projectCode,
                taskId.Trim(),
                cancellationToken);

            if (!deleted)
                throw new InvalidOperationException("The task was not deleted. Please refresh and try again.");

            _logger.LogInformation(
                "Task deleted. ProjectCode: {ProjectCode}, TaskId: {TaskId}, UserId: {UserId}",
                projectCode,
                taskId,
                currentUser.UserId);
        }

        private static void ValidateCreateModel(NewtaskModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Name))
                throw new InvalidOperationException("Task name is required.");

            if (string.IsNullOrWhiteSpace(model.Priority))
                throw new InvalidOperationException("Task priority is required.");

            if (string.IsNullOrWhiteSpace(model.Status))
                throw new InvalidOperationException("Task status is required.");

            if (!model.BaselineStartDate.HasValue)
                throw new InvalidOperationException("Baseline start date is required.");

            if (!model.BaselineEndDate.HasValue)
                throw new InvalidOperationException("Baseline end date is required.");

            if (model.BaselineStartDate.Value.Date > model.BaselineEndDate.Value.Date)
                throw new InvalidOperationException("Baseline start date cannot be later than baseline end date.");

            if (model.BaselineCost < 0)
                throw new InvalidOperationException("Baseline cost cannot be negative.");

            if (model.BaselineWorkHrs < 0)
                throw new InvalidOperationException("Baseline work hours cannot be negative.");

            model.Name = model.Name.Trim();
            model.Priority = model.Priority.Trim();
            model.Status = model.Status.Trim();
            model.Notes = model.Notes?.Trim() ?? string.Empty;
            model.Tasktype = string.IsNullOrWhiteSpace(model.Tasktype)
                ? "Non-Fixed"
                : model.Tasktype.Trim();
        }

        private static void ValidateUpdateModel(TaskModel model)
        {
            if (string.IsNullOrWhiteSpace(model.Name))
                throw new InvalidOperationException("Task name is required.");

            if (string.IsNullOrWhiteSpace(model.Priority))
                throw new InvalidOperationException("Task priority is required.");

            if (string.IsNullOrWhiteSpace(model.Status))
                throw new InvalidOperationException("Task status is required.");

            if (!model.BaselineStartDate.HasValue)
                throw new InvalidOperationException("Baseline start date is required.");

            if (!model.BaselineEndDate.HasValue)
                throw new InvalidOperationException("Baseline end date is required.");

            if (model.BaselineStartDate.Value.Date > model.BaselineEndDate.Value.Date)
                throw new InvalidOperationException("Baseline start date cannot be later than baseline end date.");

            if (model.BaselineCost < 0)
                throw new InvalidOperationException("Baseline cost cannot be negative.");

            model.Name = model.Name.Trim();
            model.Priority = model.Priority.Trim();
            model.Status = model.Status.Trim();
            model.Notes = model.Notes?.Trim() ?? string.Empty;
        }

        private async Task ValidateParentAsync(
            string projectCode,
            string taskId,
            string? parentTaskId,
            bool isNewTask,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(parentTaskId))
                return;

            parentTaskId = parentTaskId.Trim();

            if (!isNewTask &&
                string.Equals(parentTaskId, taskId, StringComparison.OrdinalIgnoreCase))
            {
                throw new InvalidOperationException("A task cannot be its own parent.");
            }

            var parentExists = await _taskRepository.TaskExistsAsync(
                projectCode,
                parentTaskId,
                cancellationToken);

            if (!parentExists)
                throw new InvalidOperationException("The selected parent task does not exist in the current project.");

            var allTasks = await _taskRepository.GetTasksForProjectAsync(
                projectCode,
                cancellationToken);

            if (!isNewTask && CreatesParentCycle(taskId, parentTaskId, allTasks))
                throw new InvalidOperationException("Invalid parent selection. A task cannot be placed under its own child task.");
        }

        private async Task<string> ValidateAndNormalizePredecessorAsync(
            string projectCode,
            string currentTaskId,
            string? predecessor,
            CancellationToken cancellationToken)
        {
            if (string.IsNullOrWhiteSpace(predecessor))
                return string.Empty;

            predecessor = predecessor.Trim();

            var predecessorTaskId = ExtractLeadingTaskId(predecessor);

            if (string.IsNullOrWhiteSpace(predecessorTaskId))
                return string.Empty;

            if (string.Equals(predecessorTaskId, currentTaskId, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("A task cannot be its own predecessor.");

            var predecessorExists = await _taskRepository.TaskExistsAsync(
                projectCode,
                predecessorTaskId,
                cancellationToken);

            if (!predecessorExists)
                throw new InvalidOperationException("The selected predecessor does not exist in the current project.");

            var allTasks = await _taskRepository.GetTasksForProjectAsync(
                projectCode,
                cancellationToken);

            if (CreatesPredecessorCycle(currentTaskId, predecessorTaskId, allTasks))
                throw new InvalidOperationException("Invalid predecessor selection. Circular task dependency detected.");

            if (predecessor.Any(char.IsLetter))
                return predecessor;

            return $"{predecessorTaskId}FS";
        }

        private static bool CreatesParentCycle(
            string taskId,
            string selectedParentId,
            IReadOnlyList<TaskModel> allTasks)
        {
            var currentParent = selectedParentId;

            while (!string.IsNullOrWhiteSpace(currentParent))
            {
                if (string.Equals(currentParent, taskId, StringComparison.OrdinalIgnoreCase))
                    return true;

                var parent = allTasks.FirstOrDefault(x =>
                    string.Equals(x.Id, currentParent, StringComparison.OrdinalIgnoreCase));

                currentParent = parent?.Parentid ?? string.Empty;
            }

            return false;
        }

        private static bool CreatesPredecessorCycle(
            string currentTaskId,
            string predecessorTaskId,
            IReadOnlyList<TaskModel> allTasks)
        {
            var graph = new Dictionary<string, List<string>>(StringComparer.OrdinalIgnoreCase);

            foreach (var task in allTasks)
            {
                if (string.IsNullOrWhiteSpace(task.Id))
                    continue;

                var predecessorIds = ExtractPredecessorIds(task.Predecessor);

                foreach (var pred in predecessorIds)
                {
                    if (!graph.TryGetValue(task.Id, out var list))
                    {
                        list = new List<string>();
                        graph[task.Id] = list;
                    }

                    list.Add(pred);
                }
            }

            if (!graph.TryGetValue(currentTaskId, out var currentList))
            {
                currentList = new List<string>();
                graph[currentTaskId] = currentList;
            }

            currentList.Add(predecessorTaskId);

            var visiting = new HashSet<string>(StringComparer.OrdinalIgnoreCase);
            var visited = new HashSet<string>(StringComparer.OrdinalIgnoreCase);

            bool HasCycle(string node)
            {
                if (visiting.Contains(node))
                    return true;

                if (visited.Contains(node))
                    return false;

                visiting.Add(node);

                if (graph.TryGetValue(node, out var neighbours))
                {
                    foreach (var next in neighbours)
                    {
                        if (HasCycle(next))
                            return true;
                    }
                }

                visiting.Remove(node);
                visited.Add(node);

                return false;
            }

            return HasCycle(currentTaskId);
        }

        private static List<string> ExtractPredecessorIds(string? predecessor)
        {
            if (string.IsNullOrWhiteSpace(predecessor))
                return new List<string>();

            return predecessor
                .Split(',', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries)
                .Select(ExtractLeadingTaskId)
                .Where(x => !string.IsNullOrWhiteSpace(x))
                .ToList();
        }

        private static string ExtractLeadingTaskId(string value)
        {
            if (string.IsNullOrWhiteSpace(value))
                return string.Empty;

            var chars = value
                .Trim()
                .TakeWhile(char.IsDigit)
                .ToArray();

            return new string(chars);
        }

        private static void CollectDescendants(
            string parentId,
            Dictionary<string, List<TaskIDModel>> taskMap,
            HashSet<string> result)
        {
            if (!taskMap.TryGetValue(parentId, out var children))
                return;

            foreach (var child in children)
            {
                if (string.IsNullOrWhiteSpace(child.ID))
                    continue;

                if (result.Add(child.ID))
                    CollectDescendants(child.ID, taskMap, result);
            }
        }

        private static int CalculateDuration(
            DateTime? startDate,
            DateTime? endDate)
        {
            if (!startDate.HasValue || !endDate.HasValue)
                return 0;

            if (startDate.Value.Date > endDate.Value.Date)
                throw new InvalidOperationException("Baseline start date cannot be later than baseline end date.");

            return (endDate.Value.Date - startDate.Value.Date).Days + 1;
        }

        private async Task<string> GetRequiredSpecificProjectCodeAsync(
            CancellationToken cancellationToken)
        {
            var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

            if (!projectContext.HasProject)
                throw new InvalidOperationException("Please select a project before working with tasks.");

            if (projectContext.IsAllProjects)
                throw new InvalidOperationException("Please select a specific project before creating, updating, or deleting tasks.");

            return projectContext.ProjectId;
        }

        private async Task<AuthenticatedTaskUser> GetAuthenticatedUserAsync(
            CancellationToken cancellationToken)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                throw new UnauthorizedAccessException("The current user is not authenticated.");

            if (string.IsNullOrWhiteSpace(currentUser.UserId))
                throw new UnauthorizedAccessException("The current user ID could not be resolved.");

            return new AuthenticatedTaskUser
            {
                UserId = currentUser.UserId.Trim()
            };
        }

        private sealed class AuthenticatedTaskUser
        {
            public string UserId { get; set; } = string.Empty;
        }
        private async Task EnsureRightAsync(
            string userId,
            UserAccessRight right,
            string message,
            CancellationToken cancellationToken)
        {
            var allowed = await _rightsService.HasPermissionAsync(
                userId,
                TaskRightCode,
                right,
                cancellationToken);

            if (!allowed)
                throw new UnauthorizedAccessException(message);
        }

        private async Task EnsureAnyRightAsync(
            string userId,
            IReadOnlyList<UserAccessRight> rights,
            string message,
            CancellationToken cancellationToken)
        {
            foreach (var right in rights)
            {
                var allowed = await _rightsService.HasPermissionAsync(
                    userId,
                    TaskRightCode,
                    right,
                    cancellationToken);

                if (allowed)
                    return;
            }

            throw new UnauthorizedAccessException(message);
        }
    }
}