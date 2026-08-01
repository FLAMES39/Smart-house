namespace SmartHouse.Modules.Execution.Constants;

public static class ExecutionEventTypes
{
    public const string TaskStarted = "TaskStarted";
    public const string TaskProgressRecorded = "TaskProgressRecorded";
    public const string TaskSubmittedForVerification ="TaskSubmittedForVerification";
    public const string TaskCompletionApprovalAdvanced ="TaskCompletionApprovalAdvanced";
    public const string TaskCompletionApprovalSuperseded ="TaskCompletionApprovalSuperseded";
    public const string TaskCompletionVerified ="TaskCompletionVerified";
    public const string TaskReturnedForRework ="TaskReturnedForRework";
    public const string ParentTaskRollupRecalculated ="ParentTaskRollupRecalculated";
    public const string ProjectProgressRecalculated ="ProjectProgressRecalculated";

    public const string TaskPaused = "TaskPaused";
    public const string TaskResumed = "TaskResumed";
    public const string TaskBlocked = "TaskBlocked";
    public const string TaskUnblocked = "TaskUnblocked";
    public const string TaskCancelled = "TaskCancelled";
    public const string CancelledTaskRestored ="CancelledTaskRestored";

    public const string TaskReopenRequested = "TaskReopenRequested";
    public const string TaskReopenApprovalAdvanced ="TaskReopenApprovalAdvanced";
    public const string TaskReopenRejected = "TaskReopenRejected";
    public const string TaskReopenSuperseded ="TaskReopenSuperseded";
    public const string TaskReopened = "TaskReopened";
}
