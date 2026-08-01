using SmartHouse.Modules.Execution.Models;

namespace SmartHouse.Modules.Execution.StateMachine;

public interface IExecutionStateMachine
{
    bool TryStart(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryRecordProgress(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TrySubmitForVerification(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryVerifyCompletion(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryReturnForRework(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryPause(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryResume(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryBlock(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryUnblock(TaskExecutionState currentState, TaskExecutionState? previousOperationalState,
        out TaskExecutionState targetState, out TaskExecutionPhase targetPhase,
        out string? rejectionMessage);
    bool TryCancel(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
    bool TryRestoreCancelled(TaskExecutionState currentState, decimal targetProgress,
        out TaskExecutionState targetState, out TaskExecutionPhase targetPhase,
        out string? rejectionMessage);
    bool TryApproveReopen(TaskExecutionState currentState, out TaskExecutionState targetState,
        out TaskExecutionPhase targetPhase, out string? rejectionMessage);
}
