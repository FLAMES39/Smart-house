namespace SmartHouse.Modules.Execution.Constants;

public static class ExecutionCommandCodes
{
    public const string StartTask = "StartTask";
    public const string RecordTaskProgress = "RecordTaskProgress";
    public const string SubmitTaskForVerification = "SubmitTaskForVerification";
    public const string VerifyTaskCompletion = "VerifyTaskCompletion";
    public const string ReturnTaskForRework = "ReturnTaskForRework";
    public const string RecalculateParentRollup = "RecalculateParentRollup";

    public const string PauseTask = "PauseTask";
    public const string ResumeTask = "ResumeTask";
    public const string BlockTask = "BlockTask";
    public const string UnblockTask = "UnblockTask";
    public const string CancelTask = "CancelTask";
    public const string RestoreCancelledTask = "RestoreCancelledTask";

    public const string SubmitTaskReopenRequest = "SubmitTaskReopenRequest";
    public const string ApproveTaskReopen = "ApproveTaskReopen";
    public const string RejectTaskReopen = "RejectTaskReopen";
}
