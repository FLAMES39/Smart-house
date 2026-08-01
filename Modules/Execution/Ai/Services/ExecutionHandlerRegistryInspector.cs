using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Outbox.Interfaces;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionHandlerRegistryInspector
    : IExecutionHandlerRegistryInspector
{
    private readonly IReadOnlyList<IExecutionEventHandler> _handlers;
    private readonly ILogger<ExecutionHandlerRegistryInspector> _logger;

    public ExecutionHandlerRegistryInspector(
        IEnumerable<IExecutionEventHandler> handlers,
        ILogger<ExecutionHandlerRegistryInspector> logger)
    {
        ArgumentNullException.ThrowIfNull(handlers);

        _handlers = handlers
            .OrderBy(handler => handler.Order)
            .ThenBy(
                handler => handler.HandlerName,
                StringComparer.OrdinalIgnoreCase)
            .ToArray();

        _logger = logger ??
            throw new ArgumentNullException(nameof(logger));
    }

    public ExecutionHandlerRegistrySnapshot Inspect(
        string eventType)
    {
        if (string.IsNullOrWhiteSpace(eventType))
        {
            return new ExecutionHandlerRegistrySnapshot
            {
                InspectionSucceeded = false,
                InspectionWarnings =
                [
                    "The event type is empty, so the handler registry " +
                    "could not be evaluated."
                ]
            };
        }

        var matching = new List<string>();
        var warnings = new List<string>();

        foreach (var handler in _handlers)
        {
            try
            {
                if (!handler.CanHandle(eventType.Trim()))
                    continue;

                var handlerName = handler.HandlerName?.Trim();

                if (string.IsNullOrWhiteSpace(handlerName))
                {
                    warnings.Add(
                        "A matching execution handler has an empty name.");

                    continue;
                }

                matching.Add(handlerName);
            }
            catch (Exception ex)
            {
                warnings.Add(
                    $"Handler registry inspection failed for " +
                    $"'{handler.HandlerName}'.");

                _logger.LogWarning(
                    ex,
                    "Execution AI handler inspection failed. " +
                    "EventType: {EventType}, Handler: {Handler}",
                    eventType,
                    handler.HandlerName);
            }
        }

        var duplicateNames = matching
            .GroupBy(
                name => name,
                StringComparer.OrdinalIgnoreCase)
            .Where(group => group.Count() > 1)
            .Select(group => group.Key)
            .ToArray();

        foreach (var duplicate in duplicateNames)
        {
            warnings.Add(
                $"Handler name '{duplicate}' is registered more than once.");
        }

        var names = matching
            .Distinct(StringComparer.OrdinalIgnoreCase)
            .OrderBy(name => name, StringComparer.OrdinalIgnoreCase)
            .ToArray();

        return new ExecutionHandlerRegistrySnapshot
        {
            InspectionSucceeded = warnings.Count == 0,
            HasRegisteredHandler = names.Length > 0,
            RegisteredHandlerNames = names,
            InspectionWarnings = warnings
        };
    }
}