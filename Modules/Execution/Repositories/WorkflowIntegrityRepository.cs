using Dapper;
using SmartHouse.Modules.Execution.Governance.Platform.Constants;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Governance.Platform.Repositories;

public sealed class WorkflowIntegrityRepository : IWorkflowIntegrityRepository
{
    private const string CompletionModule = "taskexecution";
    private const string CompletionSubModule = "TaskCompletion";
    private const string ReopenModule = "taskexecution";
    private const string ReopenSubModule = "TaskReopen";
    private readonly IDatabaseTransactionRunner _transactions;

    public WorkflowIntegrityRepository(IDatabaseTransactionRunner transactions) =>
        _transactions = transactions ?? throw new ArgumentNullException(nameof(transactions));

    public Task<WorkflowIntegrityScanResult> ScanAsync(WorkflowIntegrityScanRequest request, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);
        return _transactions.ExecuteAsync(async (connection, transaction, token) =>
        {
            var started = DateTime.UtcNow;
            await InsertScanAsync(connection, transaction, request, started, token);
            var issues = new List<WorkflowIntegrityIssue>();
            if (request.IncludeCompletion)
                issues.AddRange(await ScanRequestTypeAsync(connection, transaction, request, "taskcompletionapprovalrequest", CompletionModule, CompletionSubModule, token));
            if (request.IncludeReopen)
                issues.AddRange(await ScanRequestTypeAsync(connection, transaction, request, "taskreopenrequest", ReopenModule, ReopenSubModule, token));
            foreach (var issue in issues)
                await InsertIssueAsync(connection, transaction, issue, token);
            var completed = DateTime.UtcNow;
            await connection.ExecuteAsync(new CommandDefinition(
                "UPDATE executionworkflowintegrityscan SET scanstatus='Completed', issuecount=@IssueCount, criticalcount=@CriticalCount, warningcount=@WarningCount, completedatutc=@CompletedAtUtc WHERE scanid=@ScanId;",
                new { ScanId=request.ScanId.ToString("D"), IssueCount=issues.Count, CriticalCount=issues.Count(x=>x.Severity=="Critical"), WarningCount=issues.Count(x=>x.Severity=="Warning"), CompletedAtUtc=completed }, transaction, cancellationToken:token));
            return new WorkflowIntegrityScanResult { ScanId=request.ScanId, DatabaseCode=request.DatabaseCode, IssueCount=issues.Count, CriticalCount=issues.Count(x=>x.Severity=="Critical"), WarningCount=issues.Count(x=>x.Severity=="Warning"), StartedAtUtc=started, CompletedAtUtc=completed, Issues=issues };
        }, connectionName: request.DatabaseCode.Trim(), isolationLevel:IsolationLevel.ReadCommitted, cancellationToken:cancellationToken);
    }

    private static async Task<IReadOnlyList<WorkflowIntegrityIssue>> ScanRequestTypeAsync(IDbConnection c, IDbTransaction tx, WorkflowIntegrityScanRequest request, string table, string module, string submodule, CancellationToken token)
    {
        var sql = $"""
        SELECT r.requestno RequestNo, r.projectcode ProjectCode, CAST(r.taskid AS SIGNED) TaskId,
               r.workflowcode WorkflowCode, r.currentrolecode CurrentRoleCode, r.requeststatus RequestStatus,
               r.submittedversion SubmittedVersion, r.activekey ActiveKey,
               s.version ExecutionVersion,
               (SELECT COUNT(*) FROM pendingapproval p WHERE p.refno=r.requestno AND p.module=@Module AND p.submodule=@SubModule) PendingCount,
               (SELECT MAX(p.rolecode) FROM pendingapproval p WHERE p.refno=r.requestno AND p.module=@Module AND p.submodule=@SubModule) PendingRoleCode,
               (SELECT MAX(p.workflowcode) FROM pendingapproval p WHERE p.refno=r.requestno AND p.module=@Module AND p.submodule=@SubModule) PendingWorkflowCode,
               (SELECT COUNT(*) FROM workflow w WHERE w.workflowcode=r.workflowcode) WorkflowCount,
               (SELECT MAX(COALESCE(w.isactive,0)) FROM workflow w WHERE w.workflowcode=r.workflowcode) WorkflowActive,
               (SELECT COUNT(*) FROM workflowroles wr WHERE wr.rolecode=r.currentrolecode) RoleCount,
               (SELECT COUNT(*) FROM users u WHERE u.workflowrolecode=r.currentrolecode AND COALESCE(u.isactive,0)=1) ActiveRoleUsers
        FROM {table} r
        LEFT JOIN taskexecutionstate s ON s.projectcode=r.projectcode AND s.taskid=r.taskid
        WHERE (@ProjectCode IS NULL OR r.projectcode=@ProjectCode);
        """;
        var rows = await c.QueryAsync<RequestIntegrityRow>(new CommandDefinition(sql,new { request.ProjectCode, Module=module, SubModule=submodule },tx,cancellationToken:token));
        var result = new List<WorkflowIntegrityIssue>();
        foreach(var r in rows)
        {
            void Add(string type,string severity,string expected,string actual,string desc,string action,bool repairable) => result.Add(new WorkflowIntegrityIssue { IssueId=Guid.NewGuid(), ScanId=request.ScanId, DatabaseCode=request.DatabaseCode, IssueType=type, Severity=severity, Module=module, SubModule=submodule, RequestNo=r.RequestNo, ProjectCode=r.ProjectCode, TaskId=r.TaskId, ExpectedValue=expected, ActualValue=actual, Description=desc, RecommendedAction=action, AutoRepairable=repairable, Status=GovernanceStatuses.Open, DetectedAtUtc=DateTime.UtcNow });
            var pending = string.Equals(r.RequestStatus,"Pending",StringComparison.OrdinalIgnoreCase);
            if(pending && r.PendingCount==0) Add(WorkflowIntegrityIssueTypes.MissingPendingApproval,"Critical","1 pendingapproval","0","Pending workflow request has no actionable approval row.","Recreate the pending approval from the request's workflow and current role.",true);
            if(!pending && r.PendingCount>0) Add(WorkflowIntegrityIssueTypes.TerminalRequestHasPendingApproval,"Critical","0 pendingapproval",r.PendingCount.ToString(),"Terminal workflow request still has actionable approval rows.","Delete the stale pending approval rows.",true);
            if(r.PendingCount>1) Add(WorkflowIntegrityIssueTypes.DuplicatePendingApproval,"Critical","1",r.PendingCount.ToString(),"Workflow request has duplicate pending approval rows.","Keep one canonical row and remove duplicates.",true);
            if(pending && r.PendingCount>0 && !string.Equals(r.CurrentRoleCode,r.PendingRoleCode,StringComparison.OrdinalIgnoreCase)) Add(WorkflowIntegrityIssueTypes.RoleMismatch,"Critical",r.CurrentRoleCode,r.PendingRoleCode??"<null>","Request role and pending approval role differ.","Synchronize pending approval to the request current role.",true);
            if(pending && r.PendingCount>0 && !string.Equals(r.WorkflowCode,r.PendingWorkflowCode,StringComparison.OrdinalIgnoreCase)) Add(WorkflowIntegrityIssueTypes.WorkflowMismatch,"Critical",r.WorkflowCode,r.PendingWorkflowCode??"<null>","Request workflow and pending approval workflow differ.","Synchronize pending approval workflow code.",true);
            if(r.WorkflowCount==0) Add(WorkflowIntegrityIssueTypes.MissingWorkflow,"Critical",r.WorkflowCode,"Missing","Request references a workflow definition that does not exist.","Configure the referenced workflow or supersede the request.",false);
            else if(r.WorkflowActive!=1) Add(WorkflowIntegrityIssueTypes.InactiveWorkflow,"Warning","Active","Inactive","Request references an inactive workflow.","Review whether the request should finish under the frozen workflow or be superseded.",false);
            if(r.RoleCount==0) Add(WorkflowIntegrityIssueTypes.MissingRole,"Critical",r.CurrentRoleCode,"Missing","Current workflow role does not exist.","Create/correct the role or route the request through an approved repair.",false);
            else if(pending && r.ActiveRoleUsers==0) Add(WorkflowIntegrityIssueTypes.RoleWithoutActiveUsers,"Warning",">=1 active user","0","Current workflow role has no active users.","Assign an active user or create a governed delegation.",false);
            if(pending && r.ExecutionVersion.HasValue && r.ExecutionVersion.Value!=r.SubmittedVersion) Add(WorkflowIntegrityIssueTypes.StaleExecutionVersion,"Critical",r.SubmittedVersion.ToString(),r.ExecutionVersion.Value.ToString(),"Pending request was created for an older execution version.","Supersede the stale request; do not apply its decision to the newer execution state.",false);
            if(pending && string.IsNullOrWhiteSpace(r.ActiveKey)) Add(WorkflowIntegrityIssueTypes.PendingRequestHasNullActiveKey,"Warning","Non-null active key","Null","Pending request has no active uniqueness key.","Restore the canonical project/task active key after checking for duplicates.",true);
        }
        return result;
    }

    public Task<GovernanceOperationResult> RepairAsync(WorkflowRepairCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        return _transactions.ExecuteAsync(async (c,tx,token)=>
        {
            var issue=await c.QuerySingleOrDefaultAsync<RepairIssueRow>(new CommandDefinition("SELECT issueid IssueId, issuetype IssueType, module Module, submodule SubModule, requestno RequestNo, status Status, rowversion RowVersion FROM executionworkflowintegrityissue WHERE issueid=@IssueId FOR UPDATE;",new{IssueId=command.IssueId.ToString("D")},tx,cancellationToken:token));
            if(issue is null) return Fail(command,"IssueNotFound","The integrity issue was not found.");
            if(issue.RowVersion!=command.ExpectedIssueVersion) return Fail(command,"ConcurrencyConflict","The issue changed after it was loaded.");
            if(!string.Equals(issue.Status,GovernanceStatuses.Open,StringComparison.OrdinalIgnoreCase) && !string.Equals(issue.Status,GovernanceStatuses.Acknowledged,StringComparison.OrdinalIgnoreCase)) return Fail(command,"IssueNotActionable","The issue is no longer actionable.");
            var affected = issue.IssueType switch
            {
                WorkflowIntegrityIssueTypes.MissingPendingApproval => await RecreatePendingAsync(c,tx,issue,token),
                WorkflowIntegrityIssueTypes.TerminalRequestHasPendingApproval => await DeletePendingAsync(c,tx,issue,token),
                WorkflowIntegrityIssueTypes.DuplicatePendingApproval => await DeduplicatePendingAsync(c,tx,issue,token),
                WorkflowIntegrityIssueTypes.RoleMismatch or WorkflowIntegrityIssueTypes.WorkflowMismatch => await SynchronizePendingAsync(c,tx,issue,token),
                WorkflowIntegrityIssueTypes.PendingRequestHasNullActiveKey => await RestoreActiveKeyAsync(c,tx,issue,token),
                _ => 0
            };
            if(affected==0) return Fail(command,"RepairNotApplied","The issue could not be automatically repaired or no longer exists.");
            await c.ExecuteAsync(new CommandDefinition("UPDATE executionworkflowintegrityissue SET status='Resolved', resolvedbyuserid=@UserId, resolvedatutc=UTC_TIMESTAMP(6), resolutioncomment=@Comment, rowversion=rowversion+1 WHERE issueid=@IssueId AND rowversion=@ExpectedVersion; INSERT INTO executionworkflowrepairoperation(operationid,issueid,operationstatus,reasoncode,justification,actoruserid,actordisplayname,createdatutc,completedatutc,resultcode,resultmessage) VALUES(@OperationId,@IssueId,'Completed',@ReasonCode,@Justification,@UserId,@DisplayName,UTC_TIMESTAMP(6),UTC_TIMESTAMP(6),'Succeeded','Repair applied.');",new{OperationId=command.OperationId.ToString("D"),IssueId=command.IssueId.ToString("D"),command.ReasonCode,command.Justification,UserId=command.Actor.UserId,DisplayName=command.Actor.DisplayName,ExpectedVersion=command.ExpectedIssueVersion,Comment=command.Justification},tx,cancellationToken:token));
            return new GovernanceOperationResult{OperationId=command.OperationId,Succeeded=true,ResultCode="Succeeded",Message="The workflow integrity issue was repaired and audited."};
        },connectionName:command.DatabaseCode.Trim(),isolationLevel:IsolationLevel.Serializable,cancellationToken:cancellationToken);
    }

    public Task<IReadOnlyList<WorkflowIntegrityIssue>> GetOpenIssuesAsync(string databaseCode,int take,CancellationToken cancellationToken=default)=>_transactions.ExecuteAsync<IReadOnlyList<WorkflowIntegrityIssue>>(async(c,tx,t)=> (await c.QueryAsync<WorkflowIntegrityIssue>(new CommandDefinition("SELECT issueid IssueId, scanid ScanId, databasecode DatabaseCode, issuetype IssueType, severity Severity, module Module, submodule SubModule, requestno RequestNo, projectcode ProjectCode, taskid TaskId, expectedvalue ExpectedValue, actualvalue ActualValue, description Description, recommendedaction RecommendedAction, autorepairable AutoRepairable, status Status, detectedatutc DetectedAtUtc FROM executionworkflowintegrityissue WHERE status IN ('Open','Acknowledged') ORDER BY FIELD(severity,'Critical','Warning','Info'), detectedatutc DESC LIMIT @Take;",new{Take=Math.Clamp(take,1,200)},tx,cancellationToken:t))).AsList(),connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);

    private static Task InsertScanAsync(IDbConnection c,IDbTransaction tx,WorkflowIntegrityScanRequest r,DateTime started,CancellationToken t)=>c.ExecuteAsync(new CommandDefinition("INSERT INTO executionworkflowintegrityscan(scanid,databasecode,projectcode,scanstatus,requestedbyuserid,startedatutc) VALUES(@ScanId,@DatabaseCode,@ProjectCode,'Running',@UserId,@Started);",new{ScanId=r.ScanId.ToString("D"),r.DatabaseCode,r.ProjectCode,UserId=r.Actor.UserId,Started=started},tx,cancellationToken:t));
    private static Task InsertIssueAsync(IDbConnection c,IDbTransaction tx,WorkflowIntegrityIssue i,CancellationToken t)=>c.ExecuteAsync(new CommandDefinition("INSERT IGNORE INTO executionworkflowintegrityissue(issueid,scanid,databasecode,issuetype,severity,module,submodule,requestno,projectcode,taskid,expectedvalue,actualvalue,description,recommendedaction,autorepairable,status,detectedatutc,rowversion) VALUES(@IssueId,@ScanId,@DatabaseCode,@IssueType,@Severity,@Module,@SubModule,@RequestNo,@ProjectCode,@TaskId,@ExpectedValue,@ActualValue,@Description,@RecommendedAction,@AutoRepairable,@Status,@DetectedAtUtc,1);",new{IssueId=i.IssueId.ToString("D"),ScanId=i.ScanId.ToString("D"),i.DatabaseCode,i.IssueType,i.Severity,i.Module,i.SubModule,i.RequestNo,i.ProjectCode,i.TaskId,i.ExpectedValue,i.ActualValue,i.Description,i.RecommendedAction,i.AutoRepairable,i.Status,i.DetectedAtUtc},tx,cancellationToken:t));
    private static string RequestTable(string sub)=>sub==CompletionSubModule?"taskcompletionapprovalrequest":"taskreopenrequest";
    private static async Task<int> RecreatePendingAsync(IDbConnection c,IDbTransaction tx,RepairIssueRow i,CancellationToken t){var table=RequestTable(i.SubModule);return await c.ExecuteAsync(new CommandDefinition($"INSERT INTO pendingapproval(module,refno,rolecode,workflowcode,timestamp,sendercode,resourceid,submodule,refcode) SELECT @Module,r.requestno,r.currentrolecode,r.workflowcode,UTC_TIMESTAMP(),r.requestedbyuserid,r.requestedbyuserid,@SubModule,r.projectcode FROM {table} r WHERE r.requestno=@RequestNo AND r.requeststatus='Pending' AND NOT EXISTS(SELECT 1 FROM pendingapproval p WHERE p.module=@Module AND p.submodule=@SubModule AND p.refno=r.requestno);",new{i.Module,i.SubModule,i.RequestNo},tx,cancellationToken:t));}
    private static Task<int> DeletePendingAsync(IDbConnection c,IDbTransaction tx,RepairIssueRow i,CancellationToken t)=>c.ExecuteAsync(new CommandDefinition("DELETE FROM pendingapproval WHERE module=@Module AND submodule=@SubModule AND refno=@RequestNo;",i,tx,cancellationToken:t));
    private static Task<int> DeduplicatePendingAsync(IDbConnection c,IDbTransaction tx,RepairIssueRow i,CancellationToken t)=>c.ExecuteAsync(new CommandDefinition("DELETE p FROM pendingapproval p JOIN pendingapproval keep ON keep.module=p.module AND keep.submodule=p.submodule AND keep.refno=p.refno AND keep.autonumber<p.autonumber WHERE p.module=@Module AND p.submodule=@SubModule AND p.refno=@RequestNo;",i,tx,cancellationToken:t));
    private static async Task<int> SynchronizePendingAsync(IDbConnection c,IDbTransaction tx,RepairIssueRow i,CancellationToken t){var table=RequestTable(i.SubModule);return await c.ExecuteAsync(new CommandDefinition($"UPDATE pendingapproval p JOIN {table} r ON r.requestno=p.refno SET p.rolecode=r.currentrolecode,p.workflowcode=r.workflowcode WHERE p.module=@Module AND p.submodule=@SubModule AND p.refno=@RequestNo AND r.requeststatus='Pending';",i,tx,cancellationToken:t));}
    private static async Task<int> RestoreActiveKeyAsync(IDbConnection c,IDbTransaction tx,RepairIssueRow i,CancellationToken t){var table=RequestTable(i.SubModule);return await c.ExecuteAsync(new CommandDefinition($"UPDATE {table} SET activekey=CONCAT(projectcode,':',taskid),rowversion=rowversion+1 WHERE requestno=@RequestNo AND requeststatus='Pending' AND activekey IS NULL AND NOT EXISTS(SELECT 1 FROM {table} x WHERE x.activekey=CONCAT({table}.projectcode,':',{table}.taskid));",i,tx,cancellationToken:t));}
    private static GovernanceOperationResult Fail(WorkflowRepairCommand c,string code,string message)=>new(){OperationId=c.OperationId,Succeeded=false,ResultCode=code,Message=message};
    private sealed record RequestIntegrityRow{public string RequestNo{get;init;}="";public string ProjectCode{get;init;}="";public int TaskId{get;init;}public string WorkflowCode{get;init;}="";public string CurrentRoleCode{get;init;}="";public string RequestStatus{get;init;}="";public long SubmittedVersion{get;init;}public string? ActiveKey{get;init;}public long? ExecutionVersion{get;init;}public int PendingCount{get;init;}public string? PendingRoleCode{get;init;}public string? PendingWorkflowCode{get;init;}public int WorkflowCount{get;init;}public int WorkflowActive{get;init;}public int RoleCount{get;init;}public int ActiveRoleUsers{get;init;}}
    private sealed record RepairIssueRow{public Guid IssueId{get;init;}public string IssueType{get;init;}="";public string Module{get;init;}="";public string SubModule{get;init;}="";public string RequestNo{get;init;}="";public string Status{get;init;}="";public long RowVersion{get;init;}}
}
