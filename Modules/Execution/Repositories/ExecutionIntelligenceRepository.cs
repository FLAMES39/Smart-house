using System.Text.Json;
using Dapper;
//using SmartHouse.Modules.Execution.Intelligence.Constants;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;
using SmartHouse.Modules.Security.Database.Transactions;

namespace SmartHouse.Modules.Execution.Intelligence.Repositories;

public sealed class ExecutionIntelligenceRepository : IExecutionIntelligenceRepository
{
    private readonly IDatabaseTransactionRunner _transactions;
    private readonly ILogger<ExecutionIntelligenceRepository> _logger;
    private static readonly JsonSerializerOptions JsonOptions = new(JsonSerializerDefaults.Web);

    public ExecutionIntelligenceRepository(IDatabaseTransactionRunner transactions, ILogger<ExecutionIntelligenceRepository> logger)
    {
        _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public Task<IReadOnlyList<string>> GetProjectCodesAsync(string databaseCode, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync<IReadOnlyList<string>>(async (c, tx, token) =>
        {
            var rows = await c.QueryAsync<string>(new CommandDefinition("SELECT DISTINCT TRIM(projectid) FROM tasks WHERE projectid IS NOT NULL AND TRIM(projectid)<>'' ORDER BY TRIM(projectid);", transaction: tx, cancellationToken: token));
            return rows.Where(x => !string.IsNullOrWhiteSpace(x)).Distinct(StringComparer.OrdinalIgnoreCase).ToArray();
        }, connectionName: databaseCode.Trim(), cancellationToken: cancellationToken);

    public Task<IReadOnlyList<TaskIntelligenceSourceRow>> LoadTaskSourcesAsync(string databaseCode, string projectCode, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync<IReadOnlyList<TaskIntelligenceSourceRow>>(async (c, tx, token) =>
        {
            const string sql = """
            SELECT
                TRIM(t.projectid) ProjectCode, TRIM(t.id) TaskId, COALESCE(t.name,'') TaskName,
                NULLIF(TRIM(t.parentid),'') ParentTaskId, COALESCE(t.Priority,'') Priority,
                t.baselinestartdate BaselineStartText, t.baselineenddate BaselineEndText,
                t.startdate ActualStartText, t.enddate ActualEndText,
                t.baselineduration BaselineDurationText, t.duration DurationText,
                t.baselineworkhrs BaselineWorkHoursText, t.work WorkHoursText,
                t.progress ProgressText, t.status Status, t.predecessor Predecessor,
                s.executionstate ExecutionState, s.executionphase ExecutionPhase,
                s.verificationstatus VerificationStatus, s.statereasoncode StateReasonCode,
                s.stateeffectiveatutc StateEffectiveAtUtc, s.expectedresolutionatutc ExpectedResolutionAtUtc,
                s.lastchangedatutc LastChangedAtUtc, COALESCE(s.version,0) ExecutionVersion,
                COALESCE(h.HistoryEventCount,0) HistoryEventCount,
                COALESCE(h.ProgressEventCount,0) ProgressEventCount,
                COALESCE(h.ReworkEventCount,0) ReworkEventCount,
                COALESCE(h.BlockEventCount,0) BlockEventCount,
                COALESCE(h.PauseEventCount,0) PauseEventCount,
                COALESCE(h.VerificationSubmissionCount,0) VerificationSubmissionCount,
                h.FirstExecutionEventAtUtc, h.LastExecutionEventAtUtc,
                h.FirstRecordedProgress, h.LastRecordedProgress,
                COALESCE(a.AssignedResourceCount,0) AssignedResourceCount,
                COALESCE(a.ActiveAssignedResourceCount,0) ActiveAssignedResourceCount,
                COALESCE(a.TotalAssignedUnits,0) TotalAssignedUnits,
                COALESCE(a.MaximumSingleResourceUnits,0) MaximumSingleResourceUnits,
                0 OpenDependencyCount, 0 TotalDependencyCount
            FROM tasks t
            LEFT JOIN taskexecutionstate s
              ON s.projectcode COLLATE utf8mb4_unicode_ci = CONVERT(TRIM(t.projectid) USING utf8mb4) COLLATE utf8mb4_unicode_ci
             AND s.taskid COLLATE utf8mb4_unicode_ci = CONVERT(TRIM(t.id) USING utf8mb4) COLLATE utf8mb4_unicode_ci
            LEFT JOIN (
                SELECT projectcode,taskid,COUNT(*) HistoryEventCount,
                    SUM(commandcode='RecordTaskProgress') ProgressEventCount,
                    SUM(commandcode='ReturnTaskForRework') ReworkEventCount,
                    SUM(commandcode='BlockTask') BlockEventCount,
                    SUM(commandcode='PauseTask') PauseEventCount,
                    SUM(commandcode='SubmitTaskForVerification') VerificationSubmissionCount,
                    MIN(performedatutc) FirstExecutionEventAtUtc,MAX(performedatutc) LastExecutionEventAtUtc,
                    SUBSTRING_INDEX(GROUP_CONCAT(COALESCE(newprogress,previousprogress) ORDER BY autonumber ASC),',',1)+0 FirstRecordedProgress,
                    SUBSTRING_INDEX(GROUP_CONCAT(COALESCE(newprogress,previousprogress) ORDER BY autonumber DESC),',',1)+0 LastRecordedProgress
                FROM taskexecutionhistory GROUP BY projectcode,taskid
            ) h ON h.projectcode=s.projectcode AND h.taskid=s.taskid
            LEFT JOIN (
                SELECT ProjectCode,TaskId,COUNT(DISTINCT ResourceId) AssignedResourceCount,
                    COUNT(DISTINCT CASE WHEN isactive=1 AND allocationstatus IN ('Active','Assigned','Approved') THEN ResourceId END) ActiveAssignedResourceCount,
                    SUM(CASE WHEN isactive=1 THEN COALESCE(Unit,0) ELSE 0 END) TotalAssignedUnits,
                    MAX(CASE WHEN isactive=1 THEN COALESCE(Unit,0) ELSE 0 END) MaximumSingleResourceUnits
                FROM assignments
                GROUP BY ProjectCode,TaskId
            ) a ON CONVERT(a.ProjectCode USING utf8mb4) COLLATE utf8mb4_unicode_ci = CONVERT(TRIM(t.projectid) USING utf8mb4) COLLATE utf8mb4_unicode_ci
               AND CONVERT(a.TaskId USING utf8mb4) COLLATE utf8mb4_unicode_ci = CONVERT(TRIM(t.id) USING utf8mb4) COLLATE utf8mb4_unicode_ci
            WHERE TRIM(t.projectid)=@ProjectCode
            ORDER BY t.autonumber;
            """;
            var rows = await c.QueryAsync<TaskIntelligenceSourceRow>(new CommandDefinition(sql, new { ProjectCode = projectCode.Trim() }, tx, cancellationToken: token));
            return rows.ToArray();
        }, connectionName: databaseCode.Trim(), cancellationToken: cancellationToken);

    public Task<Guid> BeginRunAsync(string databaseCode, string modelVersion, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async (c, tx, token) =>
        {
            var id = Guid.NewGuid();
            await c.ExecuteAsync(new CommandDefinition("INSERT INTO executionintelligencerun(runid,databasecode,modelversion,runstatus,startedatutc) VALUES(@RunId,@DatabaseCode,@ModelVersion,'Running',UTC_TIMESTAMP(6));", new { RunId=id, DatabaseCode=databaseCode.Trim(), ModelVersion=modelVersion }, tx, cancellationToken:token));
            return id;
        }, connectionName:databaseCode.Trim(), cancellationToken:cancellationToken);

    public Task SaveTaskForecastAsync(TaskIntelligenceFeatures features, TaskForecast forecast, IReadOnlyList<IntelligenceRecommendation> recommendations, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async (c, tx, token) =>
        {
            const string featureSql="""
            INSERT INTO executiontaskintelligencefeature(featureid,runid,databasecode,projectcode,taskid,calculatedatutc,progresspercent,expectedprogresspercent,schedulevariancepercent,progressvelocityperday,remainingprogresspercent,estimatedremainingdays,daysuntilbaselineend,dayssincelastactivity,historyeventcount,reworkeventcount,blockeventcount,pauseeventcount,assignedresourcecount,resourceconcentrationpercent,resourceloadpercent,opendependencycount,totaldependencycount,dependencyexposurepercent,executionstate,priority,dataqualityscore,featurejson)
            VALUES(UUID(),@RunId,@DatabaseCode,@ProjectCode,@TaskId,@CalculatedAtUtc,@ProgressPercent,@ExpectedProgressPercent,@ScheduleVariancePercent,@ProgressVelocityPerDay,@RemainingProgressPercent,@EstimatedRemainingDays,@DaysUntilBaselineEnd,@DaysSinceLastActivity,@HistoryEventCount,@ReworkEventCount,@BlockEventCount,@PauseEventCount,@AssignedResourceCount,@ResourceConcentrationPercent,@ResourceLoadPercent,@OpenDependencyCount,@TotalDependencyCount,@DependencyExposurePercent,@ExecutionState,@Priority,@DataQualityScore,@FeatureJson);
            """;
            await c.ExecuteAsync(new CommandDefinition(featureSql,new { forecast.RunId,forecast.DatabaseCode,features.ProjectCode,features.TaskId,features.CalculatedAtUtc,features.ProgressPercent,features.ExpectedProgressPercent,features.ScheduleVariancePercent,features.ProgressVelocityPerDay,features.RemainingProgressPercent,features.EstimatedRemainingDays,features.DaysUntilBaselineEnd,features.DaysSinceLastActivity,features.HistoryEventCount,features.ReworkEventCount,features.BlockEventCount,features.PauseEventCount,features.AssignedResourceCount,features.ResourceConcentrationPercent,features.ResourceLoadPercent,features.OpenDependencyCount,features.TotalDependencyCount,features.DependencyExposurePercent,features.ExecutionState,features.Priority,features.DataQualityScore,FeatureJson=JsonSerializer.Serialize(features,JsonOptions)},tx,cancellationToken:token));

            const string forecastSql="""
            INSERT INTO executiontaskforecast(forecastid,runid,databasecode,projectcode,taskid,taskname,calculatedatutc,baselineendutc,forecastendutc,forecastcompletionprobability,riskscore,risklevel,forecaststatus,forecastdelaydays,confidencescore,modelversion,factorsjson)
            VALUES(@ForecastId,@RunId,@DatabaseCode,@ProjectCode,@TaskId,@TaskName,@CalculatedAtUtc,@BaselineEndUtc,@ForecastEndUtc,@ForecastCompletionProbability,@RiskScore,@RiskLevel,@ForecastStatus,@ForecastDelayDays,@ConfidenceScore,@ModelVersion,@FactorsJson)
            ON DUPLICATE KEY UPDATE taskname=VALUES(taskname),calculatedatutc=VALUES(calculatedatutc),baselineendutc=VALUES(baselineendutc),forecastendutc=VALUES(forecastendutc),forecastcompletionprobability=VALUES(forecastcompletionprobability),riskscore=VALUES(riskscore),risklevel=VALUES(risklevel),forecaststatus=VALUES(forecaststatus),forecastdelaydays=VALUES(forecastdelaydays),confidencescore=VALUES(confidencescore),modelversion=VALUES(modelversion),factorsjson=VALUES(factorsjson);
            """;
            await c.ExecuteAsync(new CommandDefinition(forecastSql,new { forecast.ForecastId,forecast.RunId,forecast.DatabaseCode,forecast.ProjectCode,forecast.TaskId,forecast.TaskName,forecast.CalculatedAtUtc,forecast.BaselineEndUtc,forecast.ForecastEndUtc,forecast.ForecastCompletionProbability,forecast.RiskScore,forecast.RiskLevel,forecast.ForecastStatus,forecast.ForecastDelayDays,forecast.ConfidenceScore,forecast.ModelVersion,FactorsJson=JsonSerializer.Serialize(forecast.Factors,JsonOptions)},tx,cancellationToken:token));

            foreach(var r in recommendations)
            {
                await c.ExecuteAsync(new CommandDefinition("""
                INSERT INTO executionintelligencerecommendation(recommendationid,forecastid,databasecode,projectcode,taskid,recommendationcode,title,description,priority,recommendationstatus,suggestedownerrolecode,createdatutc,expiresatutc,rowversion)
                VALUES(@RecommendationId,@ForecastId,@DatabaseCode,@ProjectCode,@TaskId,@RecommendationCode,@Title,@Description,@Priority,@Status,@SuggestedOwnerRoleCode,@CreatedAtUtc,@ExpiresAtUtc,1)
                ON DUPLICATE KEY UPDATE forecastid=VALUES(forecastid),title=VALUES(title),description=VALUES(description),priority=VALUES(priority),expiresatutc=VALUES(expiresatutc),rowversion=rowversion+1;
                """,r,tx,cancellationToken:token));
            }
            return true;
        }, connectionName:forecast.DatabaseCode.Trim(), cancellationToken:cancellationToken);

    public Task SaveProjectForecastAsync(ProjectForecast f, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async(c,tx,token)=>
        {
            await c.ExecuteAsync(new CommandDefinition("""
            INSERT INTO executionprojectforecast(forecastid,runid,databasecode,projectcode,calculatedatutc,totaltasks,activetasks,atrisktasks,criticaltasks,averageriskscore,forecastcompletionprobability,forecastprojectendutc,forecastdelaydays,risklevel,confidencescore,modelversion)
            VALUES(@ForecastId,@RunId,@DatabaseCode,@ProjectCode,@CalculatedAtUtc,@TotalTasks,@ActiveTasks,@AtRiskTasks,@CriticalTasks,@AverageRiskScore,@ForecastCompletionProbability,@ForecastProjectEndUtc,@ForecastDelayDays,@RiskLevel,@ConfidenceScore,@ModelVersion)
            ON DUPLICATE KEY UPDATE calculatedatutc=VALUES(calculatedatutc),totaltasks=VALUES(totaltasks),activetasks=VALUES(activetasks),atrisktasks=VALUES(atrisktasks),criticaltasks=VALUES(criticaltasks),averageriskscore=VALUES(averageriskscore),forecastcompletionprobability=VALUES(forecastcompletionprobability),forecastprojectendutc=VALUES(forecastprojectendutc),forecastdelaydays=VALUES(forecastdelaydays),risklevel=VALUES(risklevel),confidencescore=VALUES(confidencescore),modelversion=VALUES(modelversion);
            """,f,tx,cancellationToken:token)); return true;
        },connectionName:f.DatabaseCode.Trim(),cancellationToken:cancellationToken);

    public Task CompleteRunAsync(IntelligenceRunSummary s, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async(c,tx,token)=>{await c.ExecuteAsync(new CommandDefinition("UPDATE executionintelligencerun SET runstatus='Completed',completedatutc=@CompletedAtUtc,projectcount=@ProjectCount,taskcount=@TaskCount,atrisktaskcount=@AtRiskTaskCount,criticaltaskcount=@CriticalTaskCount,recommendationcount=@RecommendationCount,error=NULL WHERE runid=@RunId;",s,tx,cancellationToken:token));return true;},connectionName:s.DatabaseCode.Trim(),cancellationToken:cancellationToken);

    public Task FailRunAsync(string databaseCode, Guid runId, string error, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async(c,tx,token)=>{await c.ExecuteAsync(new CommandDefinition("UPDATE executionintelligencerun SET runstatus='Failed',completedatutc=UTC_TIMESTAMP(6),error=@Error WHERE runid=@RunId;",new{RunId=runId,Error=error.Length>4000?error[..4000]:error},tx,cancellationToken:token));return true;},connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);

    public Task<IntelligenceDashboard> GetDashboardAsync(string databaseCode, string? projectCode, int take, CancellationToken cancellationToken = default) =>
        _transactions.ExecuteAsync(async(c,tx,token)=>
        {
            var p=projectCode?.Trim();
            var project=string.IsNullOrWhiteSpace(p)?null:await c.QueryFirstOrDefaultAsync<ProjectForecast>(new CommandDefinition("SELECT forecastid,runid,databasecode,projectcode,calculatedatutc,totaltasks,activetasks,atrisktasks,criticaltasks,averageriskscore,forecastcompletionprobability,forecastprojectendutc,forecastdelaydays,risklevel,confidencescore,modelversion FROM executionprojectforecast WHERE projectcode=@ProjectCode ORDER BY calculatedatutc DESC LIMIT 1;",new{ProjectCode=p},tx,cancellationToken:token));
            var tasks=(await c.QueryAsync<TaskForecast>(new CommandDefinition("""
            SELECT f.forecastid,f.runid,f.databasecode,f.projectcode,f.taskid,f.taskname,f.calculatedatutc,f.baselineendutc,f.forecastendutc,f.forecastcompletionprobability,f.riskscore,f.risklevel,f.forecaststatus,f.forecastdelaydays,f.confidencescore,f.modelversion
            FROM executiontaskforecast f INNER JOIN (SELECT projectcode,taskid,MAX(calculatedatutc) mx FROM executiontaskforecast WHERE (@ProjectCode IS NULL OR projectcode=@ProjectCode) GROUP BY projectcode,taskid) x ON x.projectcode=f.projectcode AND x.taskid=f.taskid AND x.mx=f.calculatedatutc
            ORDER BY f.riskscore DESC LIMIT @Take;
            """,new{ProjectCode=p,Take=Math.Clamp(take,1,200)},tx,cancellationToken:token))).ToArray();
            var recs=(await c.QueryAsync<IntelligenceRecommendation>(new CommandDefinition("SELECT recommendationid,forecastid,databasecode,projectcode,taskid,recommendationcode,title,description,priority,recommendationstatus Status,suggestedownerrolecode,createdatutc,expiresatutc FROM executionintelligencerecommendation WHERE recommendationstatus='Open' AND (@ProjectCode IS NULL OR projectcode=@ProjectCode) ORDER BY FIELD(priority,'Critical','High','Medium','Low'),createdatutc DESC LIMIT @Take;",new{ProjectCode=p,Take=Math.Clamp(take,1,200)},tx,cancellationToken:token))).ToArray();
            var runs=(await c.QueryAsync<IntelligenceRunSummary>(new CommandDefinition("SELECT runid,databasecode,runstatus Status,startedatutc,completedatutc,projectcount,taskcount,atrisktaskcount,criticaltaskcount,recommendationcount,error FROM executionintelligencerun ORDER BY startedatutc DESC LIMIT 10;",transaction:tx,cancellationToken:token))).ToArray();
            return new IntelligenceDashboard{GeneratedAtUtc=DateTime.UtcNow,DatabaseCode=databaseCode.Trim(),ProjectCode=p,Project=project,HighestRiskTasks=tasks,OpenRecommendations=recs,RecentRuns=runs};
        },connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);
}
