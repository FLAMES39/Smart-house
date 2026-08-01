using SmartHouse.Modules.Execution.Interfaces;
using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Security.Database.Interface;

namespace SmartHouse.Modules.Execution.Repositories;

public sealed class TaskExecutionQueryRepository : ITaskExecutionQueryRepository
{
    private readonly IDapperExecutor _db;

    public TaskExecutionQueryRepository(IDapperExecutor db)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
    }

    public async Task<IReadOnlyList<TaskExecutionProjection>> GetAsync(
        string? projectCode,
        CancellationToken cancellationToken = default)
    {
        var sql = """
            SELECT
                projectcode AS ProjectCode,
                CAST(taskid AS SIGNED) AS TaskId,
                executionstate AS StateText,
                executionphase AS PhaseText,
                version AS Version,
                lastcommandid AS LastCommandId,
                COALESCE(lastcommandcode, '') AS LastCommandCode,
                blockreasoncode AS BlockReasonCode,
                blockreason AS BlockReason,
                verificationstatus AS VerificationStatus,
                lastchangedbyuserid AS LastChangedByUserId,
                lastchangedatutc AS LastChangedAtUtc
            FROM taskexecutionstate
            WHERE 1 = 1
            """;

        object parameters = new { };
        if (!string.IsNullOrWhiteSpace(projectCode))
        {
            sql += " AND projectcode = @ProjectCode ";
            parameters = new { ProjectCode = projectCode.Trim() };
        }

        sql += " ORDER BY projectcode, CAST(taskid AS SIGNED);";

        var rows = await _db.QueryAsync<Row>(
            sql,
            parameters,
            cancellationToken: cancellationToken);

        return rows.Select(Map).ToArray();
    }
    public async Task<TaskExecutionProjection?> GetTaskAsync(string projectCode,int taskId,CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(projectCode))
        {
            throw new ArgumentException(
                "Project code is required.",
                nameof(projectCode));
        }

        if (taskId <= 0)
        {
            throw new ArgumentOutOfRangeException(
                nameof(taskId),
                "Task ID must be greater than zero.");
        }

        const string sql = """
        SELECT
            projectcode AS ProjectCode,
            CAST(taskid AS SIGNED) AS TaskId,
            executionstate AS StateText,
            executionphase AS PhaseText,
            version AS Version,
            lastcommandid AS LastCommandId,
            COALESCE(lastcommandcode, '') AS LastCommandCode,
            blockreasoncode AS BlockReasonCode,
            blockreason AS BlockReason,
            verificationstatus AS VerificationStatus,
            lastchangedbyuserid AS LastChangedByUserId,
            lastchangedatutc AS LastChangedAtUtc
        FROM taskexecutionstate
        WHERE projectcode = @ProjectCode
          AND taskid = @TaskId
        LIMIT 1;
        """;

        var row = await _db.QueryFirstOrDefaultAsync<Row>(
            sql,
            new
            {
                ProjectCode = projectCode.Trim(),
                TaskId = taskId.ToString(
                    System.Globalization.CultureInfo.InvariantCulture)
            },
            cancellationToken: cancellationToken);

        return row is null
            ? null
            : Map(row);
    }
    private static TaskExecutionProjection Map(Row row) => new()
    {
        ProjectCode = row.ProjectCode,
        TaskId = row.TaskId,
        State = ParseState(row.StateText),
        Phase = ParsePhase(row.PhaseText),
        Version = row.Version,
        LastCommandId = row.LastCommandId,
        LastCommandCode = row.LastCommandCode,
        BlockReasonCode = row.BlockReasonCode,
        BlockReason = row.BlockReason,
        VerificationStatus = row.VerificationStatus,
        LastChangedByUserId = row.LastChangedByUserId,
        LastChangedAtUtc = DateTime.SpecifyKind(row.LastChangedAtUtc, DateTimeKind.Utc)
    };

    private static TaskExecutionState ParseState(string value) =>
        Enum.TryParse<TaskExecutionState>(value, true, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unknown task execution state '{value}'.");

    private static TaskExecutionPhase ParsePhase(string value) =>
        Enum.TryParse<TaskExecutionPhase>(value, true, out var parsed)
            ? parsed
            : throw new InvalidOperationException($"Unknown task execution phase '{value}'.");

    private sealed record Row
    {
        public string ProjectCode { get; init; } = string.Empty;
        public int TaskId { get; init; }
        public string StateText { get; init; } = string.Empty;
        public string PhaseText { get; init; } = string.Empty;
        public long Version { get; init; }
        public Guid? LastCommandId { get; init; }
        public string LastCommandCode { get; init; } = string.Empty;
        public string? BlockReasonCode { get; init; }
        public string? BlockReason { get; init; }
        public string? VerificationStatus { get; init; }
        public string? LastChangedByUserId { get; init; }
        public DateTime LastChangedAtUtc { get; init; }
    }
}
