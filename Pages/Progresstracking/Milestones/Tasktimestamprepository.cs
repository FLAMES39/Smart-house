

using SmartHouse.Modules.Security.Database.Interface;
using SmartHouse.Pages.Progresstracking.Milestones;
using SmartHouse.Pages.Projectinitialization.Projects.Interface;

public sealed class Tasktimestamprepository
{
    private readonly IDapperExecutor _db;
    private readonly IProjectContextService _projectContextService;

    public Tasktimestamprepository(
        IDapperExecutor db,
        IProjectContextService projectContextService)
    {
        _db = db ?? throw new ArgumentNullException(nameof(db));
        _projectContextService = projectContextService ?? throw new ArgumentNullException(nameof(projectContextService));
    }
    public async Task<IEnumerable<TasktstampModel>> GetTasksAsync(
        CancellationToken cancellationToken = default)
    {
        var projectContext = await _projectContextService.GetCurrentProjectAsync(cancellationToken);

        if (!projectContext.HasProject)
            return Array.Empty<TasktstampModel>();

        var sql = """
        SELECT 
            tpt.autonumber, 
            tpt.projectid, 
            tpt.taskid,
            t.name,
            tpt.parentid, 
            tpt.progress, 
            tpt.projectprogress, 
            tpt.status, 
            tpt.work, 
            tpt.startdate, 
            tpt.enddate, 
            CAST(
            COALESCE(
                NULLIF(TRIM(tpt.duration), ''),
                '0'
            )
            AS DECIMAL(18, 4)
            ) AS duration,
            tpt.timestamp,
            r.resourceid,
            r.resourcename
        FROM taskprogresstimestamp tpt
        INNER JOIN tasks t 
            ON tpt.taskid = t.id
           AND tpt.projectid = t.projectid
        LEFT JOIN assignments a 
            ON a.taskid = t.id
           AND a.projectcode = tpt.projectid
        LEFT JOIN resources r 
            ON r.resourceid = a.resourceid
           AND r.projectcode = tpt.projectid
        """;

        object parameters = new { };

        if (!projectContext.IsAllProjects)
        {
            sql += "\nWHERE tpt.projectid = @ProjectId\n";

            parameters = new
            {
                ProjectId = projectContext.ProjectId
            };
        }

        sql += "\nORDER BY tpt.timestamp DESC, tpt.autonumber DESC;";

        return await _db.QueryAsync<TasktstampModel>(
            sql,
            parameters,
            cancellationToken: cancellationToken);
    }
}



