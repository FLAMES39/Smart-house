using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;
using SmartHouse.Pages.Projectinitialization.Tasks.Interfaces;
using static SmartHouse.Pages.Projectinitialization.Tasks.Dtos.TaskBreakdownDtos;

namespace SmartHouse.Pages.Projectinitialization.Tasks.Services
{
    public sealed class TaskBreakdownService : ITaskBreakdownService
    {
        private const string TaskBreakdownRightCode = "taskbreakdown";
        private const string TaskBreakdownModule = "taskbreakdown";
        private const string TaskBreakdownSubModule = "TaskBreakdown";
        private const string AppCode = "SmartHouse";

        private readonly IDapperExecutor _db;
        private readonly ICurrentUserService _currentUserService;
        private readonly IOnlineUserActionRightsService _rightsService;
        private readonly IProjectContextService _projectContextService;
        private readonly IWorkflowService _workflowService;
        private readonly TaskRepository _taskRepository;
        private readonly ILogger<TaskBreakdownService> _logger;

        public TaskBreakdownService(
            IDapperExecutor db,
            ICurrentUserService currentUserService,
            IOnlineUserActionRightsService rightsService,
            IProjectContextService projectContextService,
            IWorkflowService workflowService,
            TaskRepository taskRepository,
            ILogger<TaskBreakdownService> logger)
        {
            _db = db ?? throw new ArgumentNullException(nameof(db));
            _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
            _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
            _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
            _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
            _taskRepository = taskRepository ?? throw new ArgumentNullException(nameof(taskRepository));
            _logger = logger ?? throw new ArgumentNullException(nameof(logger));
        }

        public async Task<IReadOnlyList<MyAssignedTaskItem>> GetMyAssignedTasksAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);
            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
            var resourceId = await ResolveCurrentResourceIdAsync(currentUser.UserId, cancellationToken);

            if (resourceId <= 0)
                return Array.Empty<MyAssignedTaskItem>();

            const string sql = """
                SELECT
                    t.id AS TaskId,
                    t.projectid AS ProjectCode,
                    t.name AS TaskName,
                    COALESCE(t.parentid, '') AS ParentTaskId,
                    COALESCE(pt.name, '') AS ParentTaskName,
                    COALESCE(t.predecessor, '') AS Predecessor,
                    t.baselinestartdate AS BaselineStartDate,
                    t.baselineenddate AS BaselineEndDate,
                    COALESCE(t.baselineduration, 0) AS BaselineDuration,
                    COALESCE(t.baselinecost, 0) AS BaselineCost,
                    COALESCE(t.status, '') AS Status,
                    COALESCE(t.priority, '') AS Priority,
                    CAST(COALESCE(t.progress, '0') AS DECIMAL(18,2)) AS Progress,
                    COALESCE(a.unit, 0) AS AssignedUnits,
                    r.resourceid AS ResourceId,
                    COALESCE(r.resourcename, '') AS ResourceName
                FROM assignments a
                INNER JOIN tasks t
                    ON t.id = a.taskid
                   AND t.projectid = a.projectcode
                INNER JOIN resources r
                    ON r.resourceid = a.resourceid
                   AND r.projectcode = a.projectcode
                LEFT JOIN tasks pt
                    ON pt.id = t.parentid
                   AND pt.projectid = t.projectid
                WHERE a.projectcode = @ProjectCode
                  AND a.resourceid = @ResourceId
                  AND COALESCE(r.resourcestatus, '') NOT IN ('Offboarded', 'Inactive')
                ORDER BY CAST(t.id AS UNSIGNED), t.id;
                """;

            var rows = await _db.QueryAsync<MyAssignedTaskItem>(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    ResourceId = resourceId
                },
                cancellationToken: cancellationToken);

            return rows.ToList();
        }

        public async Task<string> SubmitBreakdownRequestAsync(
            SubmitTaskBreakdownRequestInput input,
            CancellationToken cancellationToken = default)
        {
            ArgumentNullException.ThrowIfNull(input);

            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Create,
                "You do not have rights to request task breakdown.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
            var resourceId = await ResolveCurrentResourceIdAsync(currentUser.UserId, cancellationToken);

            if (resourceId <= 0)
                throw new InvalidOperationException("Your login is not linked to an active resource record.");

            input.ParentTaskId = input.ParentTaskId?.Trim() ?? string.Empty;

            if (string.IsNullOrWhiteSpace(input.ParentTaskId))
                throw new InvalidOperationException("Parent task is required.");

            if (string.IsNullOrWhiteSpace(input.Reason))
                throw new InvalidOperationException("Breakdown reason is required.");

            if (input.Items.Count == 0)
                throw new InvalidOperationException("Add at least one subtask before submitting.");

            var parentTask = await _taskRepository.GetTaskByIdAsync(
                projectCode,
                input.ParentTaskId,
                cancellationToken);

            if (parentTask is null)
                throw new InvalidOperationException("The selected parent task does not exist in the active project.");

            var assigned = await IsResourceAssignedToTaskAsync(
                projectCode,
                input.ParentTaskId,
                resourceId,
                cancellationToken);

            if (!assigned)
                throw new InvalidOperationException("You can only break down tasks that are assigned to you.");

            if (string.Equals(parentTask.Status, "Completed", StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException("Completed tasks cannot be broken down.");

            ValidateItems(input.Items);

            var workflow = await GetBreakdownWorkflowAsync(cancellationToken);

            if (workflow.Roles.Count == 0)
                throw new InvalidOperationException("Task breakdown workflow has no approval roles configured.");

            var firstRole = workflow.Roles[0];
            var requestNo = await GenerateRequestNoAsync(cancellationToken);

            const string requestSql = """
                INSERT INTO taskbreakdownrequests
                (
                    requestno,
                    projectcode,
                    parenttaskid,
                    parenttaskname,
                    requestedbyuserid,
                    requestedbyresourceid,
                    workflowcode,
                    status,
                    reason,
                    remarks,
                    requestedatutc
                )
                VALUES
                (
                    @RequestNo,
                    @ProjectCode,
                    @ParentTaskId,
                    @ParentTaskName,
                    @RequestedByUserId,
                    @RequestedByResourceId,
                    @WorkflowCode,
                    'Pending',
                    @Reason,
                    @Remarks,
                    UTC_TIMESTAMP()
                );
                """;

            await _db.ExecuteAsync(
                requestSql,
                new
                {
                    RequestNo = requestNo,
                    ProjectCode = projectCode,
                    ParentTaskId = input.ParentTaskId,
                    ParentTaskName = parentTask.Name,
                    RequestedByUserId = currentUser.UserId,
                    RequestedByResourceId = resourceId,
                    WorkflowCode = workflow.WorkflowCode,
                    Reason = input.Reason.Trim(),
                    Remarks = input.Remarks?.Trim()
                },
                cancellationToken: cancellationToken);

            var itemNo = 1;

            foreach (var item in input.Items)
            {
                item.BaselineDuration = CalculateDuration(
                    item.BaselineStartDate,
                    item.BaselineEndDate);

                const string itemSql = """
                    INSERT INTO taskbreakdownrequestitems
                    (
                        requestno,
                        projectcode,
                        itemno,
                        taskname,
                        parenttaskid,
                        predecessor,
                        baselinestartdate,
                        baselineenddate,
                        baselineduration,
                        baselinecost,
                        priority,
                        notes,
                        tasktype
                    )
                    VALUES
                    (
                        @RequestNo,
                        @ProjectCode,
                        @ItemNo,
                        @TaskName,
                        @ParentTaskId,
                        @Predecessor,
                        @BaselineStartDate,
                        @BaselineEndDate,
                        @BaselineDuration,
                        @BaselineCost,
                        @Priority,
                        @Notes,
                        @TaskType
                    );
                    """;

                await _db.ExecuteAsync(
                    itemSql,
                    new
                    {
                        RequestNo = requestNo,
                        ProjectCode = projectCode,
                        ItemNo = itemNo++,
                        TaskName = item.TaskName.Trim(),
                        ParentTaskId = input.ParentTaskId,
                        Predecessor = string.IsNullOrWhiteSpace(item.Predecessor) ? null : item.Predecessor.Trim(),
                        BaselineStartDate = item.BaselineStartDate?.ToString("yyyy-MM-dd"),
                        BaselineEndDate = item.BaselineEndDate?.ToString("yyyy-MM-dd"),
                        item.BaselineDuration,
                        item.BaselineCost,
                        Priority = item.Priority.Trim(),
                        Notes = item.Notes?.Trim(),
                        TaskType = string.IsNullOrWhiteSpace(item.TaskType) ? "Non-Fixed" : item.TaskType.Trim()
                    },
                    cancellationToken: cancellationToken);
            }

            await InsertPendingApprovalAsync(
                requestNo,
                resourceId,
                workflow.WorkflowCode,
                firstRole,
                currentUser.UserId,
                cancellationToken);

            await InsertWorkflowTrailAsync(
                requestNo,
                resourceId,
                workflow.WorkflowCode,
                "Submitted",
                0,
                firstRole,
                $"Task breakdown request submitted for parent task {input.ParentTaskId}.",
                cancellationToken);

            _logger.LogInformation(
                "Task breakdown request submitted. RequestNo: {RequestNo}, ProjectCode: {ProjectCode}, ParentTaskId: {ParentTaskId}, UserId: {UserId}",
                requestNo,
                projectCode,
                input.ParentTaskId,
                currentUser.UserId);

            return requestNo;
        }

        public async Task<IReadOnlyList<TaskBreakdownRequestListItem>> GetRequestsAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureAnyRightAsync(
                currentUser.UserId,
                new[] { UserAccessRight.View, UserAccessRight.Approve },
                "You do not have rights to view task breakdown requests.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
            var currentRole = await TryGetCurrentWorkflowRoleAsync();

            const string sql = """
                SELECT
                    r.requestno AS RequestNo,
                    r.projectcode AS ProjectCode,
                    r.parenttaskid AS ParentTaskId,
                    COALESCE(r.parenttaskname, '') AS ParentTaskName,
                    r.requestedbyuserid AS RequestedByUserId,
                    COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, r.requestedbyuserid) AS RequestedByName,
                    r.requestedbyresourceid AS RequestedByResourceId,
                    r.workflowcode AS WorkflowCode,
                    r.status AS Status,
                    COALESCE(pa.rolecode, '') AS CurrentRoleCode,
                    r.requestedatutc AS RequestedAtUtc,
                    COALESCE(r.reason, '') AS Reason,
                    COALESCE(r.remarks, '') AS Remarks,
                    COALESCE(items.itemcount, 0) AS ItemCount,
                    CASE WHEN pa.refno IS NOT NULL THEN 1 ELSE 0 END AS CanApproveCurrentUser
                FROM taskbreakdownrequests r
                LEFT JOIN users u
                    ON u.userid = r.requestedbyuserid
                LEFT JOIN (
                    SELECT requestno, COUNT(*) AS itemcount
                    FROM taskbreakdownrequestitems
                    GROUP BY requestno
                ) items
                    ON items.requestno = r.requestno
                LEFT JOIN pendingapproval pa
                    ON pa.refno = r.requestno
                   AND pa.module = @Module
                   AND pa.submodule = @SubModule
                   AND pa.rolecode = @CurrentRoleCode
                WHERE r.projectcode = @ProjectCode
                ORDER BY r.requestedatutc DESC, r.autonumber DESC;
                """;

            var rows = await _db.QueryAsync<TaskBreakdownRequestListItem>(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    Module = TaskBreakdownModule,
                    SubModule = TaskBreakdownSubModule,
                    CurrentRoleCode = currentRole
                },
                cancellationToken: cancellationToken);

            return rows.ToList();
        }

        public async Task<IReadOnlyList<TaskBreakdownRequestListItem>> GetPendingRequestsForCurrentApproverAsync(
            CancellationToken cancellationToken = default)
        {
            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Approve,
                "You do not have rights to approve task breakdown requests.",
                cancellationToken);

            var projectCode = await GetRequiredSpecificProjectCodeAsync(cancellationToken);
            var currentRole = await TryGetCurrentWorkflowRoleAsync();

            if (string.IsNullOrWhiteSpace(currentRole))
                return Array.Empty<TaskBreakdownRequestListItem>();

            const string sql = """
                SELECT
                    r.requestno AS RequestNo,
                    r.projectcode AS ProjectCode,
                    r.parenttaskid AS ParentTaskId,
                    COALESCE(r.parenttaskname, '') AS ParentTaskName,
                    r.requestedbyuserid AS RequestedByUserId,
                    COALESCE(NULLIF(TRIM(u.fullname), ''), u.username, u.userid, r.requestedbyuserid) AS RequestedByName,
                    r.requestedbyresourceid AS RequestedByResourceId,
                    r.workflowcode AS WorkflowCode,
                    r.status AS Status,
                    pa.rolecode AS CurrentRoleCode,
                    r.requestedatutc AS RequestedAtUtc,
                    COALESCE(r.reason, '') AS Reason,
                    COALESCE(r.remarks, '') AS Remarks,
                    COALESCE(items.itemcount, 0) AS ItemCount,
                    1 AS CanApproveCurrentUser
                FROM pendingapproval pa
                INNER JOIN taskbreakdownrequests r
                    ON r.requestno = pa.refno
                LEFT JOIN users u
                    ON u.userid = r.requestedbyuserid
                LEFT JOIN (
                    SELECT requestno, COUNT(*) AS itemcount
                    FROM taskbreakdownrequestitems
                    GROUP BY requestno
                ) items
                    ON items.requestno = r.requestno
                WHERE pa.module = @Module
                  AND pa.submodule = @SubModule
                  AND pa.rolecode = @RoleCode
                  AND r.projectcode = @ProjectCode
                  AND r.status = 'Pending'
                ORDER BY r.requestedatutc DESC, r.autonumber DESC;
                """;

            var rows = await _db.QueryAsync<TaskBreakdownRequestListItem>(
                sql,
                new
                {
                    Module = TaskBreakdownModule,
                    SubModule = TaskBreakdownSubModule,
                    RoleCode = currentRole,
                    ProjectCode = projectCode
                },
                cancellationToken: cancellationToken);

            return rows.ToList();
        }

        public async Task<TaskBreakdownRequestReview?> GetRequestReviewAsync(
            string requestNo,
            CancellationToken cancellationToken = default)
        {
            if (string.IsNullOrWhiteSpace(requestNo))
                return null;

            var header = (await GetRequestsAsync(cancellationToken))
                .FirstOrDefault(x => string.Equals(x.RequestNo, requestNo.Trim(), StringComparison.OrdinalIgnoreCase));

            if (header is null)
                return null;

            const string itemsSql = """
                SELECT
                    itemno AS ItemNo,
                    taskname AS TaskName,
                    parenttaskid AS ParentTaskId,
                    COALESCE(predecessor, '') AS Predecessor,
                    baselinestartdate AS BaselineStartDate,
                    baselineenddate AS BaselineEndDate,
                    baselineduration AS BaselineDuration,
                    baselinecost AS BaselineCost,
                    priority AS Priority,
                    COALESCE(notes, '') AS Notes,
                    tasktype AS TaskType,
                    COALESCE(createdtaskid, '') AS CreatedTaskId
                FROM taskbreakdownrequestitems
                WHERE requestno = @RequestNo
                ORDER BY itemno;
                """;

            var items = await _db.QueryAsync<TaskBreakdownRequestItemReview>(
                itemsSql,
                new { RequestNo = requestNo.Trim() },
                cancellationToken: cancellationToken);

            const string trailSql = """
                SELECT
                    action AS Action,
                    COALESCE(comment, '') AS Comment,
                    actiontime AS ActionTime,
                    level AS Level,
                    COALESCE(rolename, '') AS RoleName,
                    COALESCE(rolecode, '') AS RoleCode
                FROM workflowtrail
                WHERE reqno = @RequestNo
                ORDER BY actiontime;
                """;

            var trail = await _db.QueryAsync<TaskBreakdownTrailItem>(
                trailSql,
                new { RequestNo = requestNo.Trim() },
                cancellationToken: cancellationToken);

            return new TaskBreakdownRequestReview
            {
                Header = header,
                Items = items.ToList(),
                Trail = trail.ToList()
            };
        }

        public async Task ApproveAsync(
            TaskBreakdownDecisionInput input,
            CancellationToken cancellationToken = default)
        {
            await DecideAsync(
                input,
                approve: true,
                cancellationToken);
        }

        public async Task RejectAsync(
            TaskBreakdownDecisionInput input,
            CancellationToken cancellationToken = default)
        {
            await DecideAsync(
                input,
                approve: false,
                cancellationToken);
        }

        private async Task DecideAsync(
            TaskBreakdownDecisionInput input,
            bool approve,
            CancellationToken cancellationToken)
        {
            ArgumentNullException.ThrowIfNull(input);

            var currentUser = await GetAuthenticatedUserAsync(cancellationToken);

            await EnsureRightAsync(
                currentUser.UserId,
                UserAccessRight.Approve,
                "You do not have rights to approve task breakdown requests.",
                cancellationToken);

            if (string.IsNullOrWhiteSpace(input.RequestNo))
                throw new InvalidOperationException("Request number is required.");

            if (!approve && string.IsNullOrWhiteSpace(input.Comment))
                throw new InvalidOperationException("Rejection reason is required.");

            var currentRole = await TryGetCurrentWorkflowRoleAsync();

            if (string.IsNullOrWhiteSpace(currentRole))
                throw new InvalidOperationException("Your workflow role could not be resolved.");

            var pending = await GetPendingApprovalAsync(
                input.RequestNo.Trim(),
                currentRole,
                cancellationToken);

            if (pending is null)
                throw new InvalidOperationException("This request is not pending for your approval role.");

            var request = await GetRequestHeaderRawAsync(
                input.RequestNo.Trim(),
                cancellationToken);

            if (request is null)
                throw new InvalidOperationException("The selected request was not found.");

            var workflow = await GetWorkflowByCodeAsync(
                request.WorkflowCode,
                cancellationToken);

            if (workflow is null)
                throw new InvalidOperationException("Workflow definition could not be found.");

            var roles = workflow.Roles.ToList();
            var currentLevel = roles.FindIndex(x => string.Equals(x, currentRole, StringComparison.OrdinalIgnoreCase));

            if (currentLevel < 0)
                throw new InvalidOperationException("Your role is not part of this workflow.");

            await InsertWorkflowTrailAsync(
                request.RequestNo,
                request.RequestedByResourceId ?? 0,
                request.WorkflowCode,
                approve ? "Approved" : "Rejected",
                currentLevel + 1,
                currentRole,
                input.Comment?.Trim(),
                cancellationToken);

            await DeletePendingApprovalAsync(
                request.RequestNo,
                currentRole,
                cancellationToken);

            if (!approve)
            {
                const string rejectSql = """
                    UPDATE taskbreakdownrequests
                    SET
                        status = 'Rejected',
                        rejectedbyuserid = @UserId,
                        rejectedatutc = UTC_TIMESTAMP(),
                        rejectionreason = @Reason
                    WHERE requestno = @RequestNo;
                    """;

                await _db.ExecuteAsync(
                    rejectSql,
                    new
                    {
                        RequestNo = request.RequestNo,
                        UserId = currentUser.UserId,
                        Reason = input.Comment.Trim()
                    },
                    cancellationToken: cancellationToken);

                return;
            }

            var nextRole = currentLevel + 1 < roles.Count
                ? roles[currentLevel + 1]
                : string.Empty;

            if (!string.IsNullOrWhiteSpace(nextRole))
            {
                await InsertPendingApprovalAsync(
                    request.RequestNo,
                    request.RequestedByResourceId ?? 0,
                    request.WorkflowCode,
                    nextRole,
                    currentUser.UserId,
                    cancellationToken);

                return;
            }

            await FinalizeApprovalAsync(
                request,
                currentUser.UserId,
                cancellationToken);
        }

        private async Task FinalizeApprovalAsync(
            TaskBreakdownRequestListItem request,
            string approvedByUserId,
            CancellationToken cancellationToken)
        {
            var itemsReview = await GetRequestReviewAsync(
                request.RequestNo,
                cancellationToken);

            if (itemsReview is null || itemsReview.Items.Count == 0)
                throw new InvalidOperationException("No breakdown items were found for this request.");

            foreach (var item in itemsReview.Items)
            {
                var newTaskId = await _taskRepository.GetNextTaskIdAsync(
                    request.ProjectCode,
                    cancellationToken);

                var createModel = new NewtaskModel
                {
                    ID = newTaskId,
                    Name = item.TaskName,
                    ParentID = request.ParentTaskId,
                    predecessor = item.Predecessor,
                    BaselineStartDate = item.BaselineStartDate,
                    BaselineEndDate = item.BaselineEndDate,
                    BaselineDuration = Convert.ToDouble(item.BaselineDuration),
                    BaselineCost = Convert.ToDouble(item.BaselineCost),
                    BaselineWorkHrs = 0,
                    Priority = item.Priority,
                    Status = "Not Started",
                    Notes = item.Notes,
                    Tasktype = string.IsNullOrWhiteSpace(item.TaskType) ? "Non-Fixed" : item.TaskType
                };

                await _taskRepository.CreateTaskAsync(
                    request.ProjectCode,
                    newTaskId,
                    createModel,
                    cancellationToken);

                const string updateItemSql = """
                    UPDATE taskbreakdownrequestitems
                    SET createdtaskid = @CreatedTaskId
                    WHERE requestno = @RequestNo
                      AND itemno = @ItemNo;
                    """;

                await _db.ExecuteAsync(
                    updateItemSql,
                    new
                    {
                        CreatedTaskId = newTaskId,
                        RequestNo = request.RequestNo,
                        ItemNo = item.ItemNo
                    },
                    cancellationToken: cancellationToken);

                var historyNo = await GenerateHistoryNoAsync(cancellationToken);

                const string historySql = """
                    INSERT INTO taskbreakdownhistory
                    (
                        historyno,
                        requestno,
                        projectcode,
                        parenttaskid,
                        parenttaskname,
                        createdtaskid,
                        createdtaskname,
                        requestedbyuserid,
                        approvedbyuserid,
                        createdatutc
                    )
                    VALUES
                    (
                        @HistoryNo,
                        @RequestNo,
                        @ProjectCode,
                        @ParentTaskId,
                        @ParentTaskName,
                        @CreatedTaskId,
                        @CreatedTaskName,
                        @RequestedByUserId,
                        @ApprovedByUserId,
                        UTC_TIMESTAMP()
                    );
                    """;

                await _db.ExecuteAsync(
                    historySql,
                    new
                    {
                        HistoryNo = historyNo,
                        RequestNo = request.RequestNo,
                        ProjectCode = request.ProjectCode,
                        ParentTaskId = request.ParentTaskId,
                        ParentTaskName = request.ParentTaskName,
                        CreatedTaskId = newTaskId,
                        CreatedTaskName = item.TaskName,
                        RequestedByUserId = request.RequestedByUserId,
                        ApprovedByUserId = approvedByUserId
                    },
                    cancellationToken: cancellationToken);
            }

            const string approveSql = """
                UPDATE taskbreakdownrequests
                SET
                    status = 'Approved',
                    approvedbyuserid = @UserId,
                    approvedatutc = UTC_TIMESTAMP()
                WHERE requestno = @RequestNo;
                """;

            await _db.ExecuteAsync(
                approveSql,
                new
                {
                    RequestNo = request.RequestNo,
                    UserId = approvedByUserId
                },
                cancellationToken: cancellationToken);
        }

        private async Task<TaskBreakdownRequestListItem?> GetRequestHeaderRawAsync(
            string requestNo,
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT
                    requestno AS RequestNo,
                    projectcode AS ProjectCode,
                    parenttaskid AS ParentTaskId,
                    COALESCE(parenttaskname, '') AS ParentTaskName,
                    requestedbyuserid AS RequestedByUserId,
                    requestedbyresourceid AS RequestedByResourceId,
                    workflowcode AS WorkflowCode,
                    status AS Status,
                    requestedatutc AS RequestedAtUtc,
                    COALESCE(reason, '') AS Reason,
                    COALESCE(remarks, '') AS Remarks
                FROM taskbreakdownrequests
                WHERE requestno = @RequestNo
                LIMIT 1;
                """;

            return await _db.QueryFirstOrDefaultAsync<TaskBreakdownRequestListItem?>(
                sql,
                new { RequestNo = requestNo },
                cancellationToken: cancellationToken);
        }

        private async Task<TaskBreakdownWorkflowDefinition> GetBreakdownWorkflowAsync(
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT
                    workflowcode AS WorkflowCode,
                    COALESCE(level1role, '') AS Level1Role,
                    COALESCE(level2role, '') AS Level2Role,
                    COALESCE(level3role, '') AS Level3Role,
                    COALESCE(level4role, '') AS Level4Role,
                    COALESCE(level5role, '') AS Level5Role
                FROM workflow
                WHERE isactive = 1
                  AND (
                        flowtypecode = @FlowType
                        OR workflowdsc LIKE '%Task Breakdown%'
                        OR workflowdsc LIKE '%Breakdown%'
                      )
                ORDER BY workflowcode
                LIMIT 1;
                """;

            var workflow = await _db.QueryFirstOrDefaultAsync<TaskBreakdownWorkflowDefinition?>(
                sql,
                new { FlowType = TaskBreakdownModule },
                cancellationToken: cancellationToken);

            if (workflow is null)
            {
                throw new InvalidOperationException(
                    "No active workflow found for task breakdown. Configure a workflow with flowtypecode 'taskbreakdown' or description containing 'Task Breakdown'.");
            }

            return workflow;
        }

        private async Task<TaskBreakdownWorkflowDefinition?> GetWorkflowByCodeAsync(
            string workflowCode,
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT
                    workflowcode AS WorkflowCode,
                    COALESCE(level1role, '') AS Level1Role,
                    COALESCE(level2role, '') AS Level2Role,
                    COALESCE(level3role, '') AS Level3Role,
                    COALESCE(level4role, '') AS Level4Role,
                    COALESCE(level5role, '') AS Level5Role
                FROM workflow
                WHERE workflowcode = @WorkflowCode
                LIMIT 1;
                """;

            return await _db.QueryFirstOrDefaultAsync<TaskBreakdownWorkflowDefinition?>(
                sql,
                new { WorkflowCode = workflowCode },
                cancellationToken: cancellationToken);
        }

        private async Task InsertPendingApprovalAsync(
            string requestNo,
            int resourceId,
            string workflowCode,
            string roleCode,
            string senderCode,
            CancellationToken cancellationToken)
        {
            const string sql = """
                INSERT INTO pendingapproval
                (
                    module,
                    submodule,
                    refno,
                    resourceid,
                    rolecode,
                    workflowcode,
                    sendercode
                )
                VALUES
                (
                    @Module,
                    @SubModule,
                    @RefNo,
                    @ResourceId,
                    @RoleCode,
                    @WorkflowCode,
                    @SenderCode
                );
                """;

            await _db.ExecuteAsync(
                sql,
                new
                {
                    Module = TaskBreakdownModule,
                    SubModule = TaskBreakdownSubModule,
                    RefNo = requestNo,
                    ResourceId = resourceId,
                    RoleCode = roleCode,
                    WorkflowCode = workflowCode,
                    SenderCode = senderCode
                },
                cancellationToken: cancellationToken);
        }

        private async Task DeletePendingApprovalAsync(
            string requestNo,
            string roleCode,
            CancellationToken cancellationToken)
        {
            const string sql = """
                DELETE FROM pendingapproval
                WHERE module = @Module
                  AND submodule = @SubModule
                  AND refno = @RefNo
                  AND rolecode = @RoleCode;
                """;

            await _db.ExecuteAsync(
                sql,
                new
                {
                    Module = TaskBreakdownModule,
                    SubModule = TaskBreakdownSubModule,
                    RefNo = requestNo,
                    RoleCode = roleCode
                },
                cancellationToken: cancellationToken);
        }

        private async Task<TaskBreakdownRequestListItem?> GetPendingApprovalAsync(
            string requestNo,
            string roleCode,
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT
                    pa.refno AS RequestNo,
                    pa.resourceid AS RequestedByResourceId,
                    pa.workflowcode AS WorkflowCode,
                    pa.rolecode AS CurrentRoleCode
                FROM pendingapproval pa
                WHERE pa.module = @Module
                  AND pa.submodule = @SubModule
                  AND pa.refno = @RequestNo
                  AND pa.rolecode = @RoleCode
                LIMIT 1;
                """;

            return await _db.QueryFirstOrDefaultAsync<TaskBreakdownRequestListItem?>(
                sql,
                new
                {
                    Module = TaskBreakdownModule,
                    SubModule = TaskBreakdownSubModule,
                    RequestNo = requestNo,
                    RoleCode = roleCode
                },
                cancellationToken: cancellationToken);
        }

        private async Task InsertWorkflowTrailAsync(
            string requestNo,
            int resourceId,
            string workflowCode,
            string action,
            int level,
            string roleCode,
            string? comment,
            CancellationToken cancellationToken)
        {
            const string sql = """
                INSERT INTO workflowtrail
                (
                    reqno,
                    resourceid,
                    workflowcode,
                    appcode,
                    action,
                    comment,
                    actiontime,
                    level,
                    rolename,
                    rolecode
                )
                VALUES
                (
                    @RequestNo,
                    @ResourceId,
                    @WorkflowCode,
                    @AppCode,
                    @Action,
                    @Comment,
                    UTC_TIMESTAMP(),
                    @Level,
                    @RoleName,
                    @RoleCode
                );
                """;

            await _db.ExecuteAsync(
                sql,
                new
                {
                    RequestNo = requestNo,
                    ResourceId = resourceId,
                    WorkflowCode = workflowCode,
                    AppCode,
                    Action = action,
                    Comment = comment,
                    Level = level,
                    RoleName = roleCode,
                    RoleCode = roleCode
                },
                cancellationToken: cancellationToken);
        }

        private async Task<int> ResolveCurrentResourceIdAsync(
            string userId,
            CancellationToken cancellationToken)
        {
            if (int.TryParse(userId, out var directResourceId))
            {
                const string directSql = """
                    SELECT COUNT(1)
                    FROM resources
                    WHERE resourceid = @ResourceId;
                    """;

                var exists = await _db.QueryFirstOrDefaultAsync<int>(
                    directSql,
                    new { ResourceId = directResourceId },
                    cancellationToken: cancellationToken);

                if (exists > 0)
                    return directResourceId;
            }

            const string sql = """
                SELECT r.resourceid
                FROM users u
                INNER JOIN resources r
                    ON u.userid REGEXP '^[0-9]+$'
                   AND CAST(u.userid AS UNSIGNED) = CAST(r.resourceid AS UNSIGNED)
                WHERE u.userid = @UserId
                LIMIT 1;
                """;

            return await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new { UserId = userId },
                cancellationToken: cancellationToken);
        }

        private async Task<bool> IsResourceAssignedToTaskAsync(
            string projectCode,
            string taskId,
            int resourceId,
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT COUNT(1)
                FROM assignments
                WHERE projectcode = @ProjectCode
                  AND taskid = @TaskId
                  AND resourceid = @ResourceId;
                """;

            var count = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new
                {
                    ProjectCode = projectCode,
                    TaskId = taskId,
                    ResourceId = resourceId
                },
                cancellationToken: cancellationToken);

            return count > 0;
        }

        private async Task<string> GenerateRequestNoAsync(
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT COALESCE(MAX(autonumber), 0) + 1
                FROM taskbreakdownrequests;
                """;

            var next = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new { },
                cancellationToken: cancellationToken);

            return $"TBR{next:000000}";
        }

        private async Task<string> GenerateHistoryNoAsync(
            CancellationToken cancellationToken)
        {
            const string sql = """
                SELECT COALESCE(MAX(autonumber), 0) + 1
                FROM taskbreakdownhistory;
                """;

            var next = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new { },
                cancellationToken: cancellationToken);

            return $"TBH{next:000000}";
        }

        private static void ValidateItems(
            IReadOnlyList<TaskBreakdownRequestItemInput> items)
        {
            foreach (var item in items)
            {
                if (string.IsNullOrWhiteSpace(item.TaskName))
                    throw new InvalidOperationException("Each subtask must have a task name.");

                if (!item.BaselineStartDate.HasValue)
                    throw new InvalidOperationException($"Subtask '{item.TaskName}' requires a baseline start date.");

                if (!item.BaselineEndDate.HasValue)
                    throw new InvalidOperationException($"Subtask '{item.TaskName}' requires a baseline end date.");

                if (item.BaselineStartDate.Value.Date > item.BaselineEndDate.Value.Date)
                    throw new InvalidOperationException($"Subtask '{item.TaskName}' has invalid dates.");

                if (item.BaselineCost < 0)
                    throw new InvalidOperationException($"Subtask '{item.TaskName}' has invalid cost.");

                if (string.IsNullOrWhiteSpace(item.Priority))
                    throw new InvalidOperationException($"Subtask '{item.TaskName}' requires priority.");
            }
        }

        private static decimal CalculateDuration(
            DateTime? startDate,
            DateTime? endDate)
        {
            if (!startDate.HasValue || !endDate.HasValue)
                return 0;

            if (startDate.Value.Date > endDate.Value.Date)
                throw new InvalidOperationException("Baseline start date cannot be later than baseline end date.");

            return (endDate.Value.Date - startDate.Value.Date).Days + 1;
        }

        private async Task<string> TryGetCurrentWorkflowRoleAsync()
        {
            try
            {
                var role = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();
                return role?.Trim() ?? string.Empty;
            }
            catch
            {
                return string.Empty;
            }
        }

        private async Task<string> GetRequiredSpecificProjectCodeAsync(
            CancellationToken cancellationToken)
        {
            var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

            if (!projectContext.HasProject)
                throw new InvalidOperationException("Please select a project before working with tasks.");

            if (projectContext.IsAllProjects)
                throw new InvalidOperationException("Please select a specific project before working with task breakdowns.");

            return projectContext.ProjectId;
        }

        private async Task<AuthenticatedTaskBreakdownUser> GetAuthenticatedUserAsync(
            CancellationToken cancellationToken)
        {
            var currentUser = await _currentUserService.GetCurrentUserAsync(cancellationToken);

            if (!currentUser.IsAuthenticated || !currentUser.HasUser)
                throw new UnauthorizedAccessException("The current user is not authenticated.");

            if (string.IsNullOrWhiteSpace(currentUser.UserId))
                throw new UnauthorizedAccessException("The current user ID could not be resolved.");

            return new AuthenticatedTaskBreakdownUser
            {
                UserId = currentUser.UserId.Trim()
            };
        }

        private async Task EnsureRightAsync(
            string userId,
            UserAccessRight right,
            string message,
            CancellationToken cancellationToken)
        {
            var allowed = await _rightsService.HasPermissionAsync(
                userId,
                TaskBreakdownRightCode,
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
                    TaskBreakdownRightCode,
                    right,
                    cancellationToken);

                if (allowed)
                    return;
            }

            throw new UnauthorizedAccessException(message);
        }

        private sealed class AuthenticatedTaskBreakdownUser
        {
            public string UserId { get; set; } = string.Empty;
        }
    }
}