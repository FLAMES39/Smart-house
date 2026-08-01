using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.StateMachine;

public sealed class ExecutionStateMachine : IExecutionStateMachine
{
    public bool TryStart(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Prepared,
            TaskExecutionState.Executing,
            TaskExecutionPhase.Delivery,
            $"Only a Prepared task can start. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryRecordProgress(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Executing,
            TaskExecutionState.Executing,
            TaskExecutionPhase.Delivery,
            $"Progress can only be recorded while Executing. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TrySubmitForVerification(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Executing,
            TaskExecutionState.Verifying,
            TaskExecutionPhase.Verification,
            $"Only an Executing task can be submitted for verification. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryVerifyCompletion(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Verifying,
            TaskExecutionState.Completed,
            TaskExecutionPhase.Closure,
            $"Only a Verifying task can be completed. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryReturnForRework(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Verifying,
            TaskExecutionState.Executing,
            TaskExecutionPhase.Delivery,
            $"Only a Verifying task can be returned for rework. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryPause(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Executing,
            TaskExecutionState.Paused,
            TaskExecutionPhase.Delivery,
            $"Only an Executing task can be paused. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryResume(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Paused,
            TaskExecutionState.Executing,
            TaskExecutionPhase.Delivery,
            $"Only a Paused task can resume. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryBlock(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState is TaskExecutionState.Executing or TaskExecutionState.Paused,
            TaskExecutionState.Blocked,
            TaskExecutionPhase.Delivery,
            $"Only an Executing or Paused task can be blocked. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryUnblock(TaskExecutionState currentState,
        TaskExecutionState? previousOperationalState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage)
    {
        var target = previousOperationalState is TaskExecutionState.Executing or TaskExecutionState.Paused
            ? previousOperationalState.Value
            : TaskExecutionState.Executing;

        return Resolve(currentState == TaskExecutionState.Blocked && previousOperationalState.HasValue,
            target,
            TaskExecutionPhase.Delivery,
            previousOperationalState.HasValue
                ? $"Only a Blocked task can be unblocked. Current state: {currentState}."
                : "The previous operational state is missing; the task cannot be unblocked safely.",
            out targetState, out targetPhase, out rejectionMessage);
    }

    public bool TryCancel(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState is TaskExecutionState.Prepared or
            TaskExecutionState.Executing or
            TaskExecutionState.Paused or
            TaskExecutionState.Blocked or
            TaskExecutionState.Verifying,
            TaskExecutionState.Cancelled,
            TaskExecutionPhase.Closure,
            $"A task in state {currentState} cannot be cancelled.",
            out targetState, out targetPhase, out rejectionMessage);

    public bool TryRestoreCancelled(TaskExecutionState currentState,
        decimal targetProgress,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage)
    {
        var target = targetProgress <= 0m
            ? TaskExecutionState.Prepared
            : TaskExecutionState.Executing;

        var phase = target == TaskExecutionState.Prepared
            ? TaskExecutionPhase.Readiness
            : TaskExecutionPhase.Delivery;

        return Resolve(currentState == TaskExecutionState.Cancelled &&
                       targetProgress is >= 0m and < 100m,
            target,
            phase,
            currentState != TaskExecutionState.Cancelled
                ? $"Only a Cancelled task can be restored. Current state: {currentState}."
                : "Restored progress must be between 0% and less than 100%.",
            out targetState, out targetPhase, out rejectionMessage);
    }

    public bool TryApproveReopen(TaskExecutionState currentState,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage) =>
        Resolve(currentState == TaskExecutionState.Completed,
            TaskExecutionState.Executing,
            TaskExecutionPhase.Delivery,
            $"Only a Completed task can be reopened. Current state: {currentState}.",
            out targetState, out targetPhase, out rejectionMessage);

    private static bool Resolve(bool allowed,
        TaskExecutionState requestedState,
        TaskExecutionPhase requestedPhase,
        string rejection,
        out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase,
        out string? rejectionMessage)
    {
        targetState = requestedState;
        targetPhase = requestedPhase;
        rejectionMessage = allowed ? null : rejection;
        return allowed;
    }
}
