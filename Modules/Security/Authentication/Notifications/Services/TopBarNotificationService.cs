using SmartHouse.Modules.Execution.Constants;
using SmartHouse.Modules.Security.Authentication.Dtos;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Interface;
using SmartHouse.Modules.Security.Authorization.Rights.Models;
using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Modules.Security.Identity.Claims;
using SmartHouse.Modules.Workflow.Interface;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class TopBarNotificationService : ITopBarNotificationService
{
    private const string ResourceOnboardingModule = "staffonboarding";
    private const string ResourceOnboardingSubModule = "Resource";
    private const string ResourceOnboardingRightCode = "resourceonboarding";

    private const string ChildResourceCreationModule = "childresourcecreation";
    private const string ChildResourceCreationSubModule = "HumanChildResource";
    private const string ResourceCreationRightCode = "resourcecreation";

    private const string ResourceTransferModule = "resourcetransfer";
    private const string ResourceTransferSubModule = "ResourceTransfer";
    private const string ResourceTransferRightCode = "resourcetransfer";
    private const string TaskManagementRightCode = "taskmanagement";
    private const string TaskReopenModule = "taskexecution";
    private const string TaskReopenSubModule = "TaskReopen";
    private const string ResourceOffboardingModule = "resourceoffboarding";
    private const string ResourceOffboardingSubModule = "ResourceOffboarding";
    private const string ResourceOffboardingRightCode = "resourceoffboarding";
    private const string ResourceAllocationLifecycleModule = "resourceallocationlifecycle";
    private const string ResourceAllocationLifecycleSubModule = "ResourceAllocationLifecycle";
    private const string ResourceAllocationLifecycleRightCode = "resourceallocationlifecycle";
    private readonly IDapperExecutor _db;
    private readonly ICurrentUserService _currentUserService;
    private readonly IWorkflowService _workflowService;
    private readonly IOnlineUserActionRightsService _rightsService;
    private readonly ILogger<TopBarNotificationService> _logger;

    public TopBarNotificationService(
        IDapperExecutor db,
        ICurrentUserService currentUserService,
        IWorkflowService workflowService,
        IOnlineUserActionRightsService rightsService,
        ILogger<TopBarNotificationService> logger)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _currentUserService = currentUserService ?? throw new ArgumentNullException(nameof(currentUserService));
        _workflowService = workflowService ?? throw new ArgumentNullException(nameof(workflowService));
        _rightsService = rightsService ?? throw new ArgumentNullException(nameof(rightsService));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<IReadOnlyList<TopBarNotificationItem>>
     GetCurrentUserNotificationsAsync(
         CancellationToken cancellationToken = default)
    {
        var notifications = new List<TopBarNotificationItem>();

        var currentUser = await _currentUserService.GetCurrentUserAsync(
            cancellationToken);

        if (!currentUser.IsAuthenticated || !currentUser.HasUser)
            return notifications;

        var permissionChecks = await Task.WhenAll(
            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceOnboardingRightCode,
                UserAccessRight.Approve,
                cancellationToken),

            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceCreationRightCode,
                UserAccessRight.Approve,
                cancellationToken),

            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceTransferRightCode,
                UserAccessRight.Approve,
                cancellationToken),

            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceOffboardingRightCode,
                UserAccessRight.Approve,
                cancellationToken),

            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                ResourceAllocationLifecycleRightCode,
                UserAccessRight.Approve,
                cancellationToken),

            _rightsService.HasPermissionAsync(
                currentUser.UserId,
                TaskManagementRightCode,
                UserAccessRight.Approve,
                cancellationToken));

        var canApproveOnboarding = permissionChecks[0];
        var canApproveResourceCreation = permissionChecks[1];
        var canApproveResourceTransfer = permissionChecks[2];
        var canApproveResourceOffboarding = permissionChecks[3];
        var canApproveResourceAllocationLifecycle = permissionChecks[4];
        var canApproveTaskExecution = permissionChecks[5];

        if (!canApproveOnboarding &&
            !canApproveResourceCreation &&
            !canApproveResourceTransfer &&
            !canApproveResourceOffboarding &&
            !canApproveResourceAllocationLifecycle &&
            !canApproveTaskExecution)
        {
            return notifications;
        }

        var workflowRoleCode =
            await TryGetCurrentUserWorkflowRoleCodeAsync(
                currentUser.UserId,
                cancellationToken);

        if (string.IsNullOrWhiteSpace(workflowRoleCode))
            return notifications;

        if (canApproveOnboarding)
        {
            await AddResourceOnboardingNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                notifications,
                cancellationToken);
        }

        if (canApproveResourceCreation)
        {
            await AddChildResourceCreationNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                notifications,
                cancellationToken);
        }

        if (canApproveResourceTransfer ||
            canApproveResourceOffboarding)
        {
            await AddResourceLifecycleNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                canApproveResourceTransfer,
                canApproveResourceOffboarding,
                notifications,
                cancellationToken);
        }

        if (canApproveResourceAllocationLifecycle)
        {
            await AddResourceAllocationLifecycleNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                notifications,
                cancellationToken);
        }

        if (canApproveTaskExecution)
        {
            await AddTaskCompletionVerificationNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                notifications,
                cancellationToken);

            await AddTaskReopenNotificationAsync(
                currentUser.UserId,
                workflowRoleCode,
                notifications,
                cancellationToken);
        }

        return notifications;
    }
    private async Task AddTaskCompletionVerificationNotificationAsync(
    string userId,
    string workflowRoleCode,
    List<TopBarNotificationItem> notifications,
    CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT COUNT(DISTINCT request.requestno)
        FROM taskcompletionapprovalrequest request

        INNER JOIN pendingapproval pending
            ON BINARY pending.refno =
               BINARY request.requestno
           AND BINARY pending.module =
               BINARY @Module
           AND BINARY pending.submodule =
               BINARY @SubModule
           AND BINARY pending.rolecode =
               BINARY @RoleCode

        INNER JOIN taskexecutionstate executionState
            ON BINARY executionState.projectcode =
               BINARY request.projectcode
           AND BINARY executionState.taskid =
               BINARY request.taskid
           AND executionState.version =
               request.submittedversion

        WHERE BINARY request.requeststatus =
              BINARY 'Pending'

          AND BINARY request.currentrolecode =
              BINARY @RoleCode

          AND BINARY executionState.executionstate =
              BINARY 'Verifying'

          AND BINARY COALESCE(
                  executionState.verificationstatus,
                  'Pending') =
              BINARY 'Pending';
        """;

        try
        {
            var count = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new
                {
                    Module = TaskCompletionWorkflowCodes.Module,
                    SubModule = TaskCompletionWorkflowCodes.SubModule,
                    RoleCode = workflowRoleCode
                },
                cancellationToken: cancellationToken);

            if (count <= 0)
                return;

            notifications.Add(new TopBarNotificationItem
            {
                Title = "Task Completion Verification",
                Message =
                    $"{count} completed task(s) require your verification decision",
                Count = count,
                Url = "/task-completion-verification",
                IconCss = "fa-solid fa-clipboard-check"
            });

            _logger.LogInformation(
                "Topbar task completion notification added. " +
                "UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
                userId,
                workflowRoleCode,
                count);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to load task completion notifications. " +
                "UserId: {UserId}, RoleCode: {RoleCode}",
                userId,
                workflowRoleCode);
        }
    }
    private async Task AddTaskReopenNotificationAsync(
    string userId,
    string workflowRoleCode,
    List<TopBarNotificationItem> notifications,
    CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT COUNT(DISTINCT request.requestno)
        FROM taskreopenrequest request

        INNER JOIN pendingapproval pending
            ON BINARY pending.refno =
               BINARY request.requestno
           AND BINARY pending.module =
               BINARY @Module
           AND BINARY pending.submodule =
               BINARY @SubModule
           AND BINARY pending.rolecode =
               BINARY @RoleCode

        WHERE BINARY request.requeststatus =
              BINARY 'Pending'

          AND BINARY request.currentrolecode =
              BINARY @RoleCode;
        """;

        try
        {
            var count = await _db.QueryFirstOrDefaultAsync<int>(
                sql,
                new
                {
                    Module = TaskReopenModule,
                    SubModule = TaskReopenSubModule,
                    RoleCode = workflowRoleCode
                },
                cancellationToken: cancellationToken);

            if (count <= 0)
                return;

            notifications.Add(new TopBarNotificationItem
            {
                Title = "Task Reopen Approvals",
                Message =
                    $"{count} task reopen request(s) require your decision",
                Count = count,
                Url = "/task-reopen-approval",
                IconCss = "fa-solid fa-arrow-rotate-left"
            });

            _logger.LogInformation(
                "Topbar task reopen notification added. " +
                "UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
                userId,
                workflowRoleCode,
                count);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to load task reopen notifications. " +
                "UserId: {UserId}, RoleCode: {RoleCode}",
                userId,
                workflowRoleCode);
        }
    }
    private async Task AddResourceAllocationLifecycleNotificationAsync(string userId,string workflowRoleCode,List<TopBarNotificationItem> notifications,CancellationToken cancellationToken)
    {
        const string sql = """
        SELECT COUNT(*)
        FROM pendingapproval pa
        INNER JOIN resourceallocationrequests ar
            ON ar.requestno = pa.refno
           AND ar.resourceid = pa.resourceid
        WHERE pa.module = @Module
          AND pa.submodule = @SubModule
          AND pa.rolecode = @RoleCode
          AND ar.status = 'Pending';
        """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                Module = ResourceAllocationLifecycleModule,
                SubModule = ResourceAllocationLifecycleSubModule,
                RoleCode = workflowRoleCode
            },
            cancellationToken: cancellationToken);

        if (count <= 0)
            return;

        notifications.Add(new TopBarNotificationItem
        {
            Title = "Allocation Lifecycle Approvals",
            Message = $"{count} allocation request(s) need your approval",
            Count = count,
            Url = "/resource/allocation-lifecycle-requests?tab=pending",
            IconCss = "fa-solid fa-people-arrows"
        });

        _logger.LogInformation(
            "Topbar allocation lifecycle notification added. UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
            userId,
            workflowRoleCode,
            count);
    }
    private async Task<string?> TryGetCurrentUserWorkflowRoleCodeAsync(
        string userId,
        CancellationToken cancellationToken)
    {
        try
        {
            var roleCode = await _workflowService.GetCurrentUserWorkflowRoleCodeAsync();

            return string.IsNullOrWhiteSpace(roleCode)
                ? null
                : roleCode.Trim();
        }
        catch (UnauthorizedAccessException ex)
        {
            _logger.LogInformation(
                ex,
                "No workflow role found for notification lookup. UserId: {UserId}",
                userId);

            return null;
        }
        catch (InvalidOperationException ex)
        {
            _logger.LogInformation(
                ex,
                "Workflow role could not be resolved for notification lookup. UserId: {UserId}",
                userId);

            return null;
        }
    }

    private async Task AddResourceOnboardingNotificationAsync(
        string userId,
        string workflowRoleCode,
        List<TopBarNotificationItem> notifications,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM pendingapproval
            WHERE module = @Module
              AND submodule = @SubModule
              AND rolecode = @RoleCode;
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                Module = ResourceOnboardingModule,
                SubModule = ResourceOnboardingSubModule,
                RoleCode = workflowRoleCode
            },
            cancellationToken: cancellationToken);

        if (count <= 0)
            return;

        notifications.Add(new TopBarNotificationItem
        {
            Title = "Resource Onboarding",
            Message = $"{count} pending onboarding request(s)",
            Count = count,
            Url = "/resource/onboarding-approvals?tab=pending",
            IconCss = "fa-solid fa-user-check"
        });

        _logger.LogInformation(
            "Topbar onboarding notification added. UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
            userId,
            workflowRoleCode,
            count);
    }

    private async Task AddChildResourceCreationNotificationAsync(
        string userId,
        string workflowRoleCode,
        List<TopBarNotificationItem> notifications,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM pendingapproval pa
            INNER JOIN childresourcecreationrequests cr
                ON cr.requestno = pa.refno
               AND cr.requestedresourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND cr.status = 'Pending';
            """;

        var count = await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                Module = ChildResourceCreationModule,
                SubModule = ChildResourceCreationSubModule,
                RoleCode = workflowRoleCode
            },
            cancellationToken: cancellationToken);

        if (count <= 0)
            return;

        notifications.Add(new TopBarNotificationItem
        {
            Title = "Resource Creation Requests",
            Message = $"{count} pending resource creation request(s)",
            Count = count,
            Url = "/resource/child-creation-approvals",
            IconCss = "fa-solid fa-user-plus"
        });

        _logger.LogInformation(
            "Topbar child resource creation notification added. UserId: {UserId}, RoleCode: {RoleCode}, Count: {Count}",
            userId,
            workflowRoleCode,
            count);
    }

    private async Task AddResourceLifecycleNotificationAsync(
        string userId,
        string workflowRoleCode,
        bool canApproveResourceTransfer,
        bool canApproveResourceOffboarding,
        List<TopBarNotificationItem> notifications,
        CancellationToken cancellationToken)
    {
        var transferCount = 0;
        var offboardingCount = 0;

        if (canApproveResourceTransfer)
        {
            transferCount = await GetPendingTransferApprovalCountAsync(
                workflowRoleCode,
                cancellationToken);
        }

        if (canApproveResourceOffboarding)
        {
            offboardingCount = await GetPendingOffboardingApprovalCountAsync(
                workflowRoleCode,
                cancellationToken);
        }

        var totalCount = transferCount + offboardingCount;

        if (totalCount <= 0)
            return;

        var messageParts = new List<string>();

        if (transferCount > 0)
            messageParts.Add($"{transferCount} transfer");

        if (offboardingCount > 0)
            messageParts.Add($"{offboardingCount} offboarding");

        var message = $"{string.Join(" and ", messageParts)} request(s) need your approval";

        notifications.Add(new TopBarNotificationItem
        {
            Title = "Resource Lifecycle Approvals",
            Message = message,
            Count = totalCount,
            Url = "/resource/lifecycle-requests?tab=pending",
            IconCss = "fa-solid fa-arrows-rotate"
        });

        _logger.LogInformation(
            //"Topbar resource lifecycle notification added. UserId: {UserId}, RoleCode: {RoleCode}, TransferCount: {TransferCount}, OffboardingCount: {OffboardingCount}, TotalCount: {TotalCount}",
            userId,
            workflowRoleCode,
            transferCount,
            offboardingCount,
            totalCount);
    }

    private async Task<int> GetPendingTransferApprovalCountAsync(
        string workflowRoleCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM pendingapproval pa
            INNER JOIN resourcetransferrequests tr
                ON tr.requestno = pa.refno
               AND tr.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND tr.status = 'Pending';
            """;

        return await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                Module = ResourceTransferModule,
                SubModule = ResourceTransferSubModule,
                RoleCode = workflowRoleCode
            },
            cancellationToken: cancellationToken);
    }

    private async Task<int> GetPendingOffboardingApprovalCountAsync(
        string workflowRoleCode,
        CancellationToken cancellationToken)
    {
        const string sql = """
            SELECT COUNT(*)
            FROM pendingapproval pa
            INNER JOIN resourceoffboardingrequests ob
                ON ob.requestno = pa.refno
               AND ob.resourceid = pa.resourceid
            WHERE pa.module = @Module
              AND pa.submodule = @SubModule
              AND pa.rolecode = @RoleCode
              AND ob.status = 'Pending';
            """;

        return await _db.QueryFirstOrDefaultAsync<int>(
            sql,
            new
            {
                Module = ResourceOffboardingModule,
                SubModule = ResourceOffboardingSubModule,
                RoleCode = workflowRoleCode
            },
            cancellationToken: cancellationToken);
    }
}