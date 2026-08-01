using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Intelligence.Interfaces;
using SmartHouse.Modules.Execution.Intelligence.Models;

namespace SmartHouse.Modules.Execution.Intelligence.Jobs;

public sealed class ExecutionIntelligenceRecurringJob : IExecutionIntelligenceRecurringJob
{
    private readonly IExecutionIntelligenceTenantCatalog _databases;
    private readonly IExecutionPredictiveIntelligenceService _service;
    private readonly ExecutionIntelligenceOptions _options;
    private readonly ILogger<ExecutionIntelligenceRecurringJob> _logger;
    public ExecutionIntelligenceRecurringJob(IExecutionIntelligenceTenantCatalog databases,IExecutionPredictiveIntelligenceService service,IOptions<ExecutionIntelligenceOptions> options,ILogger<ExecutionIntelligenceRecurringJob> logger){_databases=databases;_service=service;_options=options.Value;_logger=logger;}
    public async Task RunAsync(CancellationToken cancellationToken=default)
    {
        var databases=await _databases.GetDatabaseCodesAsync(cancellationToken);
        using var gate=new SemaphoreSlim(_options.MaximumTenantConcurrency);
        var tasks=databases.Select(async db=>{await gate.WaitAsync(cancellationToken);try{using var timeout=CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);timeout.CancelAfter(TimeSpan.FromMinutes(_options.TenantTimeoutMinutes));await _service.RunAsync(db,null,timeout.Token);}catch(OperationCanceledException)when(cancellationToken.IsCancellationRequested){throw;}catch(Exception ex){_logger.LogError(ex,"Predictive intelligence tenant run failed. DatabaseCode: {DatabaseCode}",db);}finally{gate.Release();}});
        await Task.WhenAll(tasks);
    }
}
