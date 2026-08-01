
using SmartHouse.Modules.Execution.Application.Interfaces;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;


namespace SmartHouse.Modules.Execution.Realtime;

public sealed class Stage12RealtimeCoordinator
    : IStage12RealtimeCoordinator
{
    //private readonly ExecutionRealtimeClient _client;
    private readonly ILogger<Stage12RealtimeCoordinator> _logger;

    private bool _started;
    private bool _disposed;

    private readonly IExecutionRealtimeClient _client;

    public Stage12RealtimeCoordinator(
        IExecutionRealtimeClient client,
        ILogger<Stage12RealtimeCoordinator> logger)
    {
        _client = client
            ?? throw new ArgumentNullException(nameof(client));

        _logger = logger
            ?? throw new ArgumentNullException(nameof(logger));
    }

    public event Func<Stage12RealtimeSignal, Task>? SignalReceived;

    public Task JoinProjectAsync(
    string projectCode,
    CancellationToken cancellationToken = default)
    {
        return _client.JoinProjectAsync(
            projectCode,
            cancellationToken);
    }

    public Task JoinCurrentWorkflowRoleAsync(
        CancellationToken cancellationToken = default)
    {
        return _client.JoinCurrentWorkflowRoleAsync(
            cancellationToken);
    }
    public async Task StartAsync(
        CancellationToken cancellationToken = default)
    {
        ThrowIfDisposed();

        if (_started)
            return;

        /*
         * ExecutionRealtimeClient exposes one general UpdateReceived
         * event. Stage 12 must listen to that event and translate the
         * received update into a Stage12RealtimeSignal.
         */
        _client.UpdateReceived += OnUpdateReceivedAsync;

        try
        {
            await _client.StartAsync(cancellationToken);
            _started = true;
        }
        catch
        {
            _client.UpdateReceived -= OnUpdateReceivedAsync;
            throw;
        }
    }

    private async Task OnUpdateReceivedAsync(
        ExecutionRealtimeUpdate update)
    {
        if (_disposed || update is null)
            return;

        if (!ShouldPublish(update))
            return;

        var signal = new Stage12RealtimeSignal(
            update.Topic,
            update.ProjectCode,
            update.TaskId,
            update.CorrelationId);

        await PublishAsync(signal);
    }

    private static bool ShouldPublish(
        ExecutionRealtimeUpdate update)
    {
        if (string.IsNullOrWhiteSpace(update.Topic))
            return false;

        return string.Equals(
                   update.Topic,
                   "TaskExecutionChanged",
                   StringComparison.OrdinalIgnoreCase)
               ||
               string.Equals(
                   update.Topic,
                   "VerificationQueueChanged",
                   StringComparison.OrdinalIgnoreCase)
               ||
               string.Equals(
                   update.Topic,
                   "ReopenWorkflowQueueChanged",
                   StringComparison.OrdinalIgnoreCase)
               ||
               string.Equals(
                   update.Topic,
                   "ProjectProgressChanged",
                   StringComparison.OrdinalIgnoreCase)
               ||
               string.Equals(
                   update.Topic,
                   ExecutionRealtimeEventNames
                       .ExecutionNotificationCreated,
                   StringComparison.OrdinalIgnoreCase);
    }

    private async Task PublishAsync(
        Stage12RealtimeSignal signal)
    {
        var handlers = SignalReceived;

        if (handlers is null)
            return;

        var invocationList = handlers
            .GetInvocationList()
            .Cast<Func<Stage12RealtimeSignal, Task>>()
            .ToArray();

        foreach (var handler in invocationList)
        {
            try
            {
                await handler(signal);
            }
            catch (Exception ex)
            {
                /*
                 * One failing page subscriber should not prevent
                 * other subscribers from receiving the update.
                 */
                _logger.LogError(
                    ex,
                    "A Stage 12 realtime subscriber failed while " +
                    "processing topic {Topic} for project " +
                    "{ProjectCode} and task {TaskId}.",
                    signal.EventName,
                    signal.ProjectCode,
                    signal.TaskId);
            }
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (_disposed)
            return;

        _disposed = true;

        if (_started)
        {
            _client.UpdateReceived -= OnUpdateReceivedAsync;
            _started = false;
        }

        SignalReceived = null;

        /*
         * Only keep this line if Stage12RealtimeCoordinator owns the
         * scoped ExecutionRealtimeClient instance.
         *
         * Since both services are normally scoped together, disposing
         * it here is acceptable.
         */
        await _client.DisposeAsync();
    }

    private void ThrowIfDisposed()
    {
        ObjectDisposedException.ThrowIf(
            _disposed,
            this);
    }
}