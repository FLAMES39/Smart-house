using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Outbox.Interfaces;
using SmartHouse.Modules.Execution.Outbox.Options;
using System.Security.Cryptography;
using System.Text;

namespace SmartHouse.Modules.Execution.Outbox.Services;

public sealed class ExecutionOutboxRetryPolicy
    : IExecutionOutboxRetryPolicy
{
    private readonly ExecutionOutboxOptions _options;

    public ExecutionOutboxRetryPolicy(
        IOptions<ExecutionOutboxOptions> options)
    {
        _options = options.Value;
    }

    public DateTime CalculateNextAttemptUtc(
        Guid eventId,
        int attemptCount,
        DateTime nowUtc)
    {
        var normalizedAttempt = Math.Max(1, attemptCount);
        var exponent = Math.Min(normalizedAttempt - 1, 20);

        var rawSeconds =
            _options.BaseRetrySeconds *
            Math.Pow(2d, exponent);

        var boundedSeconds = Math.Min(
            rawSeconds,
            _options.MaximumRetrySeconds);

        var jitter = CalculateDeterministicJitter(
            eventId,
            normalizedAttempt,
            _options.RetryJitterRatio);

        var finalSeconds = Math.Max(
            1d,
            boundedSeconds * (1d + jitter));

        return EnsureUtc(nowUtc)
            .AddSeconds(finalSeconds);
    }

    private static double CalculateDeterministicJitter(
        Guid eventId,
        int attemptCount,
        double ratio)
    {
        if (ratio <= 0d)
            return 0d;

        var input =
            $"{eventId:D}:{attemptCount}";

        var bytes = SHA256.HashData(
            Encoding.UTF8.GetBytes(input));

        var value = BitConverter.ToUInt32(bytes, 0);
        var unit = value / (double)uint.MaxValue;

        return ((unit * 2d) - 1d) *
               Math.Clamp(ratio, 0d, 0.95d);
    }

    private static DateTime EnsureUtc(
        DateTime value) => value.Kind switch
    {
        DateTimeKind.Utc => value,
        DateTimeKind.Local => value.ToUniversalTime(),
        _ => DateTime.SpecifyKind(value, DateTimeKind.Utc)
    };
}
