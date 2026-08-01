using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Options;

namespace SmartHouse.Modules.Execution.Outbox.Services;

public sealed class ExecutionHandlerLeaseHeartbeat
{
    private readonly IExecutionHandlerLeaseRenewer _renewer;
    private readonly ExecutionOutboxOptions _options;
    private readonly ILogger<ExecutionHandlerLeaseHeartbeat> _logger;

    public ExecutionHandlerLeaseHeartbeat(
        IExecutionHandlerLeaseRenewer renewer,
        IOptions<ExecutionOutboxOptions> options,
        ILogger<ExecutionHandlerLeaseHeartbeat> logger)
    {
        _renewer = renewer;
        _options = options.Value;
        _logger = logger;
    }

    public async Task RunAsync(
        string databaseCode,
        Guid eventId,
        string handlerName,
        Guid handlerLockToken,
        CancellationTokenSource handlerCancellation)
    {
        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(_options.HeartbeatSeconds));

        try
        {
            while (await timer.WaitForNextTickAsync(handlerCancellation.Token))
            {
                var renewed = await _renewer.RenewAsync(
                    databaseCode,
                    eventId,
                    handlerName,
                    handlerLockToken,
                    TimeSpan.FromSeconds(_options.HandlerLeaseSeconds),
                    handlerCancellation.Token);

                if (renewed)
                    continue;

                _logger.LogError(
                    "Execution handler lease was lost. DatabaseCode: {DatabaseCode}, EventId: {EventId}, Handler: {Handler}",
                    databaseCode,
                    eventId,
                    handlerName);

                handlerCancellation.Cancel();
                return;
            }
        }
        catch (OperationCanceledException)
            when (handlerCancellation.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Execution handler lease heartbeat failed. DatabaseCode: {DatabaseCode}, EventId: {EventId}, Handler: {Handler}",
                databaseCode,
                eventId,
                handlerName);
            handlerCancellation.Cancel();
        }
    }
}
