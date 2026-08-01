using Dapper;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Models;
using SmartHouse.Modules.Security.Database.Transactions;

namespace SmartHouse.Modules.Execution.Governance.Platform.Services;

public sealed class ExecutionHealthService : IExecutionHealthService
{
    private readonly IDatabaseTransactionRunner _transactions;
    private readonly IWorkflowIntegrityRepository _integrityRepository;
    private readonly IWorkflowSlaService _slaService;
    private readonly ILogger<ExecutionHealthService> _logger;

    public ExecutionHealthService(
        IDatabaseTransactionRunner transactions,
        IWorkflowIntegrityRepository integrityRepository,
        IWorkflowSlaService slaService,
        ILogger<ExecutionHealthService> logger)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));

        _integrityRepository = integrityRepository
            ?? throw new ArgumentNullException(nameof(integrityRepository));

        _slaService = slaService
            ?? throw new ArgumentNullException(nameof(slaService));

        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ExecutionHealthSnapshot> CaptureAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        var normalizedDatabaseCode = databaseCode.Trim();

        try
        {
            return await _transactions.ExecuteAsync(
                async (connection, transaction, token) =>
                {
                    const string sql = """
                        SELECT
                            UUID() AS SnapshotId,
                            @DatabaseCode AS DatabaseCode,
                            UTC_TIMESTAMP(6) AS CapturedAtUtc,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutioncommand
                                WHERE commandstatus = 'Processing'
                            ) AS PendingCommands,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutioncommand
                                WHERE commandstatus = 'Processing'
                                  AND requestedatutc <
                                      DATE_SUB(
                                          UTC_TIMESTAMP(6),
                                          INTERVAL 10 MINUTE
                                      )
                            ) AS CommandsOlderThanTenMinutes,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutionoutbox
                                WHERE outboxstatus = 'Pending'
                            ) AS OutboxPending,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutionoutbox
                                WHERE outboxstatus = 'Retry'
                            ) AS OutboxRetry,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutionoutbox
                                WHERE outboxstatus = 'DeadLetter'
                            ) AS OutboxDeadLetter,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutionoutbox
                                WHERE outboxstatus = 'Processing'
                                  AND lockeduntilutc IS NOT NULL
                                  AND lockeduntilutc < UTC_TIMESTAMP(6)
                            ) AS ExpiredEventLeases,

                            (
                                SELECT COUNT(*)
                                FROM taskexecutioneventdelivery
                                WHERE deliverystatus = 'Processing'
                                  AND lockeduntilutc IS NOT NULL
                                  AND lockeduntilutc < UTC_TIMESTAMP(6)
                            ) AS ExpiredHandlerLeases,

                            (
                                SELECT COUNT(*)
                                FROM executionworkflowintegrityissue
                                WHERE status IN ('Open', 'Acknowledged')
                            ) AS OpenIntegrityIssues,

                            (
                                SELECT COUNT(*)
                                FROM executionworkflowslainstance
                                WHERE slastatus IN ('Active', 'Warning')
                                  AND completedatutc IS NULL
                            ) AS ActiveSlaInstances,

                            (
                                SELECT COUNT(*)
                                FROM executionworkflowslainstance
                                WHERE slastatus IN ('Breached', 'Escalated')
                                  AND completedatutc IS NULL
                            ) AS BreachedSlaInstances,

                            (
                                SELECT COUNT(*)
                                FROM executionnotificationdelivery
                                WHERE deliverystatus IN ('Failed', 'DeadLetter')
                            ) AS FailedNotificationDeliveries,

                            (
                                SELECT MIN(occurredatutc)
                                FROM taskexecutionoutbox
                                WHERE outboxstatus IN ('Pending', 'Retry')
                            ) AS OldestPendingOutboxUtc;
                        """;

                    var metrics = await connection
                        .QuerySingleOrDefaultAsync<HealthMetricsRow>(
                            new CommandDefinition(
                                sql,
                                new
                                {
                                    DatabaseCode = normalizedDatabaseCode
                                },
                                transaction,
                                cancellationToken: token));

                    if (metrics is null)
                    {
                        throw new InvalidOperationException(
                            "The execution health query returned no result.");
                    }

                    var overallStatus = DetermineOverallStatus(metrics);

                    var snapshot = new ExecutionHealthSnapshot
                    {
                        SnapshotId = metrics.SnapshotId == Guid.Empty
                            ? Guid.NewGuid()
                            : metrics.SnapshotId,

                        DatabaseCode = string.IsNullOrWhiteSpace(
                            metrics.DatabaseCode)
                            ? normalizedDatabaseCode
                            : metrics.DatabaseCode,

                        CapturedAtUtc = metrics.CapturedAtUtc == default
                            ? DateTime.UtcNow
                            : DateTime.SpecifyKind(
                                metrics.CapturedAtUtc,
                                DateTimeKind.Utc),

                        OverallStatus = overallStatus,
                        PendingCommands = metrics.PendingCommands,
                        CommandsOlderThanTenMinutes =
                            metrics.CommandsOlderThanTenMinutes,
                        OutboxPending = metrics.OutboxPending,
                        OutboxRetry = metrics.OutboxRetry,
                        OutboxDeadLetter = metrics.OutboxDeadLetter,
                        ExpiredEventLeases = metrics.ExpiredEventLeases,
                        ExpiredHandlerLeases = metrics.ExpiredHandlerLeases,
                        OpenIntegrityIssues = metrics.OpenIntegrityIssues,
                        ActiveSlaInstances = metrics.ActiveSlaInstances,
                        BreachedSlaInstances =
                            metrics.BreachedSlaInstances,
                        FailedNotificationDeliveries =
                            metrics.FailedNotificationDeliveries,
                        OldestPendingOutboxUtc =
                            metrics.OldestPendingOutboxUtc
                    };

                    const string insertSql = """
                        INSERT INTO executionhealthsnapshot
                        (
                            snapshotid,
                            databasecode,
                            capturedatutc,
                            overallstatus,
                            pendingcommands,
                            stalecommands,
                            outboxpending,
                            outboxretry,
                            outboxdeadletter,
                            expiredeventleases,
                            expiredhandlerleases,
                            openintegrityissues,
                            activeslainstances,
                            breachedslainstances,
                            failednotificationdeliveries,
                            oldestpendingoutboxutc
                        )
                        VALUES
                        (
                            @SnapshotId,
                            @DatabaseCode,
                            @CapturedAtUtc,
                            @OverallStatus,
                            @PendingCommands,
                            @CommandsOlderThanTenMinutes,
                            @OutboxPending,
                            @OutboxRetry,
                            @OutboxDeadLetter,
                            @ExpiredEventLeases,
                            @ExpiredHandlerLeases,
                            @OpenIntegrityIssues,
                            @ActiveSlaInstances,
                            @BreachedSlaInstances,
                            @FailedNotificationDeliveries,
                            @OldestPendingOutboxUtc
                        );
                        """;

                    await connection.ExecuteAsync(
                        new CommandDefinition(
                            insertSql,
                            snapshot,
                            transaction,
                            cancellationToken: token));

                    return snapshot;
                },
                connectionName: normalizedDatabaseCode,
                cancellationToken: cancellationToken);
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to capture execution health. DatabaseCode: {DatabaseCode}",
                normalizedDatabaseCode);

            throw;
        }
    }

    public async Task<GovernanceDashboard> GetDashboardAsync(
        string databaseCode,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(databaseCode);

        var normalizedDatabaseCode = databaseCode.Trim();

        try
        {
            var healthTask = CaptureAsync(
                normalizedDatabaseCode,
                cancellationToken);

            var issuesTask = _integrityRepository.GetOpenIssuesAsync(
                normalizedDatabaseCode,
                20,
                cancellationToken);

            var slaTask = _slaService.GetBreachedAsync(
                normalizedDatabaseCode,
                20,
                cancellationToken);

            await Task.WhenAll(
                healthTask,
                issuesTask,
                slaTask);

            return new GovernanceDashboard
            {
                Health = await healthTask,

                TopIssues =
                    await issuesTask
                    ?? Array.Empty<WorkflowIntegrityIssue>(),

                BreachedSlas =
                    await slaTask
                    ?? Array.Empty<WorkflowSlaInstance>()
            };
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to load execution governance dashboard. " +
                "DatabaseCode: {DatabaseCode}",
                normalizedDatabaseCode);

            throw;
        }
    }

    private static string DetermineOverallStatus(
        HealthMetricsRow metrics)
    {
        if (metrics.OutboxDeadLetter > 0 ||
            metrics.CommandsOlderThanTenMinutes > 0 ||
            metrics.BreachedSlaInstances > 0)
        {
            return "Critical";
        }

        if (metrics.OutboxRetry > 0 ||
            metrics.ExpiredEventLeases > 0 ||
            metrics.ExpiredHandlerLeases > 0 ||
            metrics.OpenIntegrityIssues > 0 ||
            metrics.FailedNotificationDeliveries > 0)
        {
            return "Degraded";
        }

        return "Healthy";
    }

    private sealed class HealthMetricsRow
    {
        public Guid SnapshotId { get; set; }
        public string DatabaseCode { get; set; } =string.Empty;
        public DateTime CapturedAtUtc { get; set; }
        public long PendingCommands { get; set; }
        public long CommandsOlderThanTenMinutes { get; set; }
        public long OutboxPending { get; set; }
        public long OutboxRetry { get; set; }
        public long OutboxDeadLetter { get; set; }
        public long ExpiredEventLeases { get; set; }
        public long ExpiredHandlerLeases { get; set; }
        public long OpenIntegrityIssues { get; set; }
        public long ActiveSlaInstances { get; set; }
        public long BreachedSlaInstances { get; set; }
        public long FailedNotificationDeliveries { get; set; }
        public DateTime? OldestPendingOutboxUtc { get; set; }
    }
}