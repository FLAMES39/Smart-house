namespace SmartHouse.Modules.Execution.Outbox.Interfaces;

public interface IExecutionOutboxRetryPolicy
{
    DateTime CalculateNextAttemptUtc(
        Guid eventId,
        int attemptCount,
        DateTime nowUtc);
}
