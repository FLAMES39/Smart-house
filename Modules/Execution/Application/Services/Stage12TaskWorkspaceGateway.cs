using Dapper;
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Application.Models;
using SmartHouse.Modules.Execution.Intelligence.Services;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Security;
using SmartHouse.Modules.Security.Database.Transactions;

namespace SmartHouse.Modules.Execution.Application.Services;

public sealed class Stage12TaskWorkspaceGateway
    : IStage12TaskWorkspaceGateway
{
    private readonly IDatabaseTransactionRunner _transactions;
    private readonly ICurrentExecutionActor _currentActor;
    private readonly IExecutionWorkspaceAccessService _workspaceAccess;

    public Stage12TaskWorkspaceGateway(
        IDatabaseTransactionRunner transactions,
        ICurrentExecutionActor currentActor,
        IExecutionWorkspaceAccessService workspaceAccess)
    {
        _transactions = transactions
            ?? throw new ArgumentNullException(nameof(transactions));
        _currentActor = currentActor
            ?? throw new ArgumentNullException(nameof(currentActor));
        _workspaceAccess = workspaceAccess
            ?? throw new ArgumentNullException(nameof(workspaceAccess));
    }

    public async Task<IReadOnlyList<Stage12TaskRow>> GetTasksAsync(
        CancellationToken cancellationToken = default)
    {
        var workspaceAccess = await _workspaceAccess.GetAsync(
            cancellationToken);

        if (!workspaceAccess.CanReadWorkspace)
        {
            throw new UnauthorizedAccessException(
                "Task workspace view permission is required.");
        }

        var actor = await _currentActor.GetAsync(cancellationToken);
        var projectCode = ResolveProjectScope(actor);

        return await _transactions.ExecuteAsync<IReadOnlyList<Stage12TaskRow>>(
            async (connection, transaction, token) =>
            {
                const string sql = """
                    SELECT
                        s.projectcode AS ProjectCode,
                        CAST(s.taskid AS SIGNED) AS TaskId,
                        CASE
                            WHEN TRIM(COALESCE(t.parentid, ''))
                                 REGEXP '^[0-9]+$'
                            THEN CAST(t.parentid AS SIGNED)
                            ELSE NULL
                        END AS ParentTaskId,
                        COALESCE(t.name, '') AS Name,
                        COALESCE(t.status, '') AS LegacyStatus,
                        CAST(
                            COALESCE(
                                NULLIF(TRIM(t.progress), ''),
                                '0'
                            ) AS DECIMAL(18, 4)
                        ) AS Progress,
                        CAST(
                            COALESCE(
                                NULLIF(TRIM(t.work), ''),
                                '0'
                            ) AS DECIMAL(18, 4)
                        ) AS Work,
                        CAST(
                            COALESCE(
                                NULLIF(TRIM(t.duration), ''),
                                '0'
                            ) AS DECIMAL(18, 4)
                        ) AS Duration,
                        COALESCE(
                            STR_TO_DATE(
                                NULLIF(TRIM(t.startdate), ''),
                                '%Y-%m-%d %H:%i:%s'
                            ),
                            STR_TO_DATE(
                                NULLIF(TRIM(t.startdate), ''),
                                '%Y-%m-%d'
                            ),
                            STR_TO_DATE(
                                NULLIF(TRIM(t.startdate), ''),
                                '%Y/%m/%d'
                            )
                        ) AS StartDate,
                        COALESCE(
                            STR_TO_DATE(
                                NULLIF(TRIM(t.enddate), ''),
                                '%Y-%m-%d %H:%i:%s'
                            ),
                            STR_TO_DATE(
                                NULLIF(TRIM(t.enddate), ''),
                                '%Y-%m-%d'
                            ),
                            STR_TO_DATE(
                                NULLIF(TRIM(t.enddate), ''),
                                '%Y/%m/%d'
                            )
                        ) AS EndDate,
                        s.executionstate AS StateText,
                        s.executionphase AS PhaseText,
                        s.verificationstatus AS VerificationStatus,
                        s.version AS Version,
                        s.statereasoncode AS ReasonCode,
                        s.statereason AS Reason,
                        s.expectedresolutionatutc
                            AS ExpectedResolutionAtUtc,
                        EXISTS
                        (
                            SELECT 1
                            FROM tasks child
                            WHERE TRIM(child.projectid) =
                                  TRIM(t.projectid)
                              AND TRIM(child.parentid) =
                                  TRIM(t.id)
                        ) AS IsParent
                    FROM taskexecutionstate s
                    INNER JOIN tasks t
                        ON CONVERT(TRIM(t.projectid) USING utf8mb4)
                           COLLATE utf8mb4_unicode_ci =
                           s.projectcode COLLATE utf8mb4_unicode_ci
                       AND CONVERT(TRIM(t.id) USING utf8mb4)
                           COLLATE utf8mb4_unicode_ci =
                           s.taskid COLLATE utf8mb4_unicode_ci
                    WHERE
                        (
                            @ProjectCode IS NULL
                            OR s.projectcode = @ProjectCode
                        )
                    ORDER BY
                        s.projectcode,
                        CAST(s.taskid AS SIGNED);
                    """;

                var rows = await connection.QueryAsync<TaskWorkspaceRow>(
                    new CommandDefinition(
                        sql,
                        new { ProjectCode = projectCode },
                        transaction,
                        cancellationToken: token));

                return rows
                    .Select(Map)
                    .ToArray();
            },
            connectionName: actor.DatabaseCode.Trim(),
            cancellationToken: cancellationToken);
    }

    private static string? ResolveProjectScope(
        ExecutionActor actor)
    {
        var projects = actor.ProjectCodes
            .Where(code => !string.IsNullOrWhiteSpace(code))
            .Select(code => code.Trim())
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .ToArray();

        if (projects.Length == 1)
            return projects[0];

        if (actor.IsAdministrator)
            return null;

        throw new UnauthorizedAccessException(
            "Select an accessible project before opening the task workspace.");
    }

    private static Stage12TaskRow Map(
        TaskWorkspaceRow row) =>
        new()
        {
            ProjectCode = row.ProjectCode,
            TaskId = row.TaskId,
            ParentTaskId = row.ParentTaskId,
            Name = row.Name,
            LegacyStatus = row.LegacyStatus,
            Progress = Math.Clamp(row.Progress, 0m, 100m),
            Work = Math.Max(0m, row.Work),
            Duration = Math.Max(0m, row.Duration),
            StartDate = row.StartDate,
            EndDate = row.EndDate,
            State = ParseState(row.StateText),
            Phase = ParsePhase(row.PhaseText),
            VerificationStatus = string.IsNullOrWhiteSpace(
                row.VerificationStatus)
                ? "Not submitted"
                : row.VerificationStatus.Trim(),
            Version = row.Version,
            IsParent = row.IsParent,
            ReasonCode = row.ReasonCode,
            Reason = row.Reason,
            ExpectedResolutionAtUtc = row.ExpectedResolutionAtUtc.HasValue
                ? EnsureUtc(row.ExpectedResolutionAtUtc.Value)
                : null
        };

    private static TaskExecutionState ParseState(
        string value) =>
        Enum.TryParse<TaskExecutionState>(
            value,
            ignoreCase: true,
            out var parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Unknown task execution state '{value}'.");

    private static TaskExecutionPhase ParsePhase(
        string value) =>
        Enum.TryParse<TaskExecutionPhase>(
            value,
            ignoreCase: true,
            out var parsed)
            ? parsed
            : throw new InvalidOperationException(
                $"Unknown task execution phase '{value}'.");

    private static DateTime EnsureUtc(
        DateTime value) =>
        value.Kind switch
        {
            DateTimeKind.Utc => value,
            DateTimeKind.Local => value.ToUniversalTime(),
            _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
        };

    private sealed class TaskWorkspaceRow
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public int? ParentTaskId { get; init; }
        public string Name { get; init; } = string.Empty;
        public string LegacyStatus { get; init; } = string.Empty;
        public decimal Progress { get; init; }
        public decimal Work { get; init; }
        public decimal Duration { get; init; }
        public DateTime? StartDate { get; init; }
        public DateTime? EndDate { get; init; }
        public string StateText { get; init; } = string.Empty;
        public string PhaseText { get; init; } = string.Empty;
        public string? VerificationStatus { get; init; }
        public long Version { get; init; }
        public string? ReasonCode { get; init; }
        public string? Reason { get; init; }
        public DateTime? ExpectedResolutionAtUtc { get; init; }
        public bool IsParent { get; init; }
    }
}
