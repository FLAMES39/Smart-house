using SmartHouse.Modules.Execution.Governance.Interfaces;
using SmartHouse.Modules.Execution.Governance.Models;

namespace SmartHouse.Modules.Execution.Governance.Services;

public sealed class ExecutionOperationContextAccessor
    : IExecutionOperationContextAccessor
{
    private static readonly AsyncLocal<Holder?> Ambient = new();

    public ExecutionOperationContext? Current => Ambient.Value?.Context;

    public IDisposable Push(ExecutionOperationContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        var previous = Ambient.Value;
        Ambient.Value = new Holder(context);
        return new Scope(previous);
    }

    private sealed record Holder(ExecutionOperationContext Context);

    private sealed class Scope : IDisposable
    {
        private readonly Holder? _previous;
        private bool _disposed;

        public Scope(Holder? previous) => _previous = previous;

        public void Dispose()
        {
            if (_disposed)
                return;
            Ambient.Value = _previous;
            _disposed = true;
        }
    }
}
