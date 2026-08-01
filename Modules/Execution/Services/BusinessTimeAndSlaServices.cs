using Dapper;
using SmartHouse.Modules.Execution.Governance.Platform.Interfaces;
using SmartHouse.Modules.Execution.Governance.Platform.Models;
using SmartHouse.Modules.Security.Database.Transactions;
using System.Data;

namespace SmartHouse.Modules.Execution.Governance.Platform.Services;

public sealed class BusinessTimeCalculator : IBusinessTimeCalculator
{
    private readonly IDatabaseTransactionRunner _transactions;
    public BusinessTimeCalculator(IDatabaseTransactionRunner transactions)=>_transactions=transactions;
    public Task<DateTime> AddWorkingMinutesAsync(string databaseCode,string calendarCode,DateTime startUtc,int minutes,CancellationToken cancellationToken=default)=>_transactions.ExecuteAsync(async(c,tx,t)=>
    {
        if(minutes<0) throw new ArgumentOutOfRangeException(nameof(minutes));
        var calendar=await c.QuerySingleOrDefaultAsync<CalendarRow>(new CommandDefinition("SELECT calendarcode CalendarCode,timezoneid TimeZoneId FROM executionbusinesscalendar WHERE calendarcode=@CalendarCode AND isactive=1;",new{CalendarCode=calendarCode.Trim()},tx,cancellationToken:t))??throw new InvalidOperationException($"Active business calendar '{calendarCode}' was not found.");
        TimeZoneInfo zone; try{zone=TimeZoneInfo.FindSystemTimeZoneById(calendar.TimeZoneId);}catch(TimeZoneNotFoundException){zone=TimeZoneInfo.Utc;}
        var periods=(await c.QueryAsync<PeriodRow>(new CommandDefinition("SELECT dayofweek DayOfWeek,starttime StartTime,endtime EndTime FROM executionbusinesscalendarworkingperiod WHERE calendarcode=@CalendarCode AND isactive=1 ORDER BY dayofweek,starttime;",new{CalendarCode=calendarCode.Trim()},tx,cancellationToken:t))).AsList();
        var holidays=(await c.QueryAsync<DateTime>(new CommandDefinition("SELECT holidaydate FROM executionbusinessholiday WHERE calendarcode=@CalendarCode AND isactive=1;",new{CalendarCode=calendarCode.Trim()},tx,cancellationToken:t))).Select(x=>x.Date).ToHashSet();
        var local=TimeZoneInfo.ConvertTimeFromUtc(DateTime.SpecifyKind(startUtc,DateTimeKind.Utc),zone); var remaining=minutes; var guard=0;
        while(remaining>0 && guard++<3700){if(holidays.Contains(local.Date)){local=local.Date.AddDays(1);continue;}var day=(int)local.DayOfWeek;var today=periods.Where(p=>p.DayOfWeek==day).ToList();if(today.Count==0){local=local.Date.AddDays(1);continue;}var consumed=false;foreach(var p in today){var ps=local.Date+p.StartTime;var pe=local.Date+p.EndTime;if(local<ps)local=ps;if(local>=pe)continue;var available=(int)Math.Floor((pe-local).TotalMinutes);if(remaining<=available){local=local.AddMinutes(remaining);remaining=0;consumed=true;break;}remaining-=available;local=pe;}if(remaining>0&&!consumed)local=local.Date.AddDays(1);else if(remaining>0)local=local.Date.AddDays(1);}if(remaining>0)throw new InvalidOperationException("Business-time calculation exceeded its safety horizon.");return TimeZoneInfo.ConvertTimeToUtc(DateTime.SpecifyKind(local,DateTimeKind.Unspecified),zone);
    },connectionName:databaseCode.Trim(),isolationLevel:IsolationLevel.ReadCommitted,cancellationToken:cancellationToken);
    private sealed record CalendarRow{public string CalendarCode{get;init;}="";public string TimeZoneId{get;init;}="UTC";}
    private sealed record PeriodRow{public int DayOfWeek{get;init;}public TimeSpan StartTime{get;init;}public TimeSpan EndTime{get;init;}}
}

public sealed class WorkflowSlaService : IWorkflowSlaService
{
    private readonly IDatabaseTransactionRunner _transactions; private readonly IBusinessTimeCalculator _businessTime;
    public WorkflowSlaService(IDatabaseTransactionRunner transactions,IBusinessTimeCalculator businessTime){_transactions=transactions;_businessTime=businessTime;}
    public async Task<int> MaterializeMissingInstancesAsync(string databaseCode,CancellationToken cancellationToken=default)
    {
        var requests=await _transactions.ExecuteAsync(async(c,tx,t)=>(await c.QueryAsync<PendingRequestRow>(new CommandDefinition("""
        SELECT r.requestno RequestNo,'taskexecution' Module,'TaskCompletion' SubModule,r.workflowcode WorkflowCode,r.currentrolecode RoleCode,r.requestedatutc StartedAtUtc
        FROM taskcompletionapprovalrequest r WHERE r.requeststatus='Pending'
        UNION ALL
        SELECT r.requestno,'taskexecution','TaskReopen',r.workflowcode,r.currentrolecode,r.requestedatutc FROM taskreopenrequest r WHERE r.requeststatus='Pending';
        """,transaction:tx,cancellationToken:t))).AsList(),connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);
        var count=0;foreach(var r in requests){var policy=await _transactions.ExecuteAsync((c,tx,t)=>c.QueryFirstOrDefaultAsync<PolicyRow>(new CommandDefinition("SELECT policycode PolicyCode,calendarcode CalendarCode,warningminutes WarningMinutes,breachminutes BreachMinutes,escalationminutes EscalationMinutes FROM executionworkflowslapolicy WHERE isactive=1 AND (workflowcode IS NULL OR workflowcode='' OR workflowcode=@WorkflowCode) AND (rolecode IS NULL OR rolecode='' OR rolecode=@RoleCode) ORDER BY CASE WHEN workflowcode=@WorkflowCode THEN 0 ELSE 1 END,CASE WHEN rolecode=@RoleCode THEN 0 ELSE 1 END,priority LIMIT 1;",r,tx,cancellationToken:t)),connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);if(policy is null)continue;var warn=await _businessTime.AddWorkingMinutesAsync(databaseCode,policy.CalendarCode,r.StartedAtUtc,policy.WarningMinutes,cancellationToken);var breach=await _businessTime.AddWorkingMinutesAsync(databaseCode,policy.CalendarCode,r.StartedAtUtc,policy.BreachMinutes,cancellationToken);var escalation=await _businessTime.AddWorkingMinutesAsync(databaseCode,policy.CalendarCode,r.StartedAtUtc,policy.EscalationMinutes,cancellationToken);count+=await _transactions.ExecuteAsync((c,tx,t)=>c.ExecuteAsync(new CommandDefinition("INSERT IGNORE INTO executionworkflowslainstance(instanceid,requestno,module,submodule,workflowcode,rolecode,policycode,startedatutc,warningatutc,breachatutc,escalationatutc,slastatus,rowversion) VALUES(UUID(),@RequestNo,@Module,@SubModule,@WorkflowCode,@RoleCode,@PolicyCode,@StartedAtUtc,@WarningAtUtc,@BreachAtUtc,@EscalationAtUtc,'Active',1);",new{r.RequestNo,r.Module,r.SubModule,r.WorkflowCode,r.RoleCode,policy.PolicyCode,r.StartedAtUtc,WarningAtUtc=warn,BreachAtUtc=breach,EscalationAtUtc=escalation},tx,cancellationToken:t)),connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);}return count;
    }
    public Task<int> EvaluateAsync(string databaseCode,CancellationToken cancellationToken=default)=>_transactions.ExecuteAsync(async(c,tx,t)=>{var changed=await c.ExecuteAsync(new CommandDefinition("UPDATE executionworkflowslainstance SET slastatus=CASE WHEN UTC_TIMESTAMP(6)>=breachatutc THEN 'Breached' WHEN UTC_TIMESTAMP(6)>=warningatutc THEN 'Warning' ELSE 'Active' END,lastcheckedatutc=UTC_TIMESTAMP(6),rowversion=rowversion+1 WHERE slastatus IN ('Active','Warning') AND completedatutc IS NULL;",transaction:tx,cancellationToken:t));await c.ExecuteAsync(new CommandDefinition("INSERT IGNORE INTO executionworkflowescalation(escalationid,instanceid,escalationlevel,escalationstatus,createdatutc) SELECT UUID(),instanceid,1,'Pending',UTC_TIMESTAMP(6) FROM executionworkflowslainstance WHERE completedatutc IS NULL AND UTC_TIMESTAMP(6)>=escalationatutc AND slastatus='Breached';",transaction:tx,cancellationToken:t));return changed;},connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);
    public Task<IReadOnlyList<WorkflowSlaInstance>> GetBreachedAsync(string databaseCode,int take,CancellationToken cancellationToken=default)=>_transactions.ExecuteAsync<IReadOnlyList<WorkflowSlaInstance>>(async(c,tx,t)=>(await c.QueryAsync<WorkflowSlaInstance>(new CommandDefinition("SELECT instanceid InstanceId,requestno RequestNo,module Module,submodule SubModule,workflowcode WorkflowCode,rolecode RoleCode,startedatutc StartedAtUtc,warningatutc WarningAtUtc,breachatutc BreachAtUtc,escalationatutc EscalationAtUtc,slastatus Status FROM executionworkflowslainstance WHERE slastatus='Breached' AND completedatutc IS NULL ORDER BY breachAtUtc LIMIT @Take;",new{Take=Math.Clamp(take,1,200)},tx,cancellationToken:t))).AsList(),connectionName:databaseCode.Trim(),cancellationToken:cancellationToken);
    private sealed record PendingRequestRow{public string RequestNo{get;init;}="";public string Module{get;init;}="";public string SubModule{get;init;}="";public string WorkflowCode{get;init;}="";public string RoleCode{get;init;}="";public DateTime StartedAtUtc{get;init;}}
    private sealed record PolicyRow{public string PolicyCode{get;init;}="";public string CalendarCode{get;init;}="";public int WarningMinutes{get;init;}public int BreachMinutes{get;init;}public int EscalationMinutes{get;init;}}
}
