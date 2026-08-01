using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Outbox.Constants;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiConfidenceService
    : IExecutionAiConfidenceService
{
    public decimal CalculateEvidenceConfidence(
        ExecutionAiEvidencePackage evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        var score = 0.45m;

        if (evidence.IsKnownEventType)
            score += 0.08m;
        else
            score -= 0.14m;

        if (!string.IsNullOrWhiteSpace(
                evidence.LastErrorCode))
        {
            score += 0.12m;
        }

        if (!string.IsNullOrWhiteSpace(
                evidence.LastError))
        {
            score += 0.05m;
        }

        if (evidence.HandlerRegistry.InspectionSucceeded)
            score += 0.08m;

        if (evidence.HandlerDeliveries.Count > 0)
            score += 0.06m;

        if (evidence.Health is not null)
            score += 0.04m;

        if (evidence.Operations.Count > 0)
            score += 0.03m;

        if (string.Equals(
                evidence.LastErrorCode,
                ExecutionOutboxErrorCodes.NoHandler,
                StringComparison.OrdinalIgnoreCase))
        {
            if (evidence.HandlerRegistry.InspectionSucceeded &&
                !evidence.HandlerRegistry.HasRegisteredHandler)
            {
                score = Math.Max(score, 0.94m);
            }
            else if (
                evidence.HandlerRegistry.HasRegisteredHandler)
            {
                // The registry may have changed after the failure.
                score = Math.Min(score, 0.74m);
            }
        }

        if (Normalize(evidence.EventStatus) is
                "retry" or "deadletter" &&
            string.IsNullOrWhiteSpace(
                evidence.LastErrorCode) &&
            string.IsNullOrWhiteSpace(
                evidence.LastError) &&
            evidence.HandlerDeliveries.Count == 0)
        {
            score -= 0.20m;
        }

        if (evidence.CollectionWarnings.Count > 0)
        {
            score -= Math.Min(
                0.18m,
                evidence.CollectionWarnings.Count * 0.04m);
        }

        return Math.Clamp(score, 0.10m, 0.98m);
    }

    public decimal Reconcile(
        decimal evidenceConfidence,
        decimal providerConfidence)
    {
        var evidence = Math.Clamp(
            evidenceConfidence,
            0m,
            1m);

        var provider = Math.Clamp(
            providerConfidence,
            0m,
            1m);

        // The model cannot claim more confidence than the verified
        // evidence permits.
        return Math.Min(evidence, provider);
    }

    public string GetLevel(decimal confidence)
    {
        var normalized = Math.Clamp(confidence, 0m, 1m);

        if (normalized >= 0.85m)
            return ExecutionAiConfidenceLevels.High;

        if (normalized >= 0.65m)
            return ExecutionAiConfidenceLevels.Moderate;

        if (normalized >= 0.40m)
            return ExecutionAiConfidenceLevels.Low;

        return ExecutionAiConfidenceLevels
            .InsufficientEvidence;
    }

    private static string Normalize(string? value) =>
        value?.Trim().ToLowerInvariant() ?? string.Empty;
}