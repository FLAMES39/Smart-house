namespace SmartHouse.Modules.Execution.Constants;

public static class TaskCompletionWorkflowCodes
{
    public const string FlowType = "taskcompletion";
    public const string Module = "taskexecution";
    public const string SubModule = "TaskCompletion";

    public const string ApproveCommand = "ApproveTaskCompletion";
    public const string RejectCommand = "RejectTaskCompletion";

    public const string ApprovalAdvancedEvent =
        ExecutionEventTypes.TaskCompletionApprovalAdvanced;

    public const string ApprovalSupersededEvent =
        ExecutionEventTypes.TaskCompletionApprovalSuperseded;

    public const string RequestAlreadyPending =
        "EXECUTION.COMPLETION_APPROVAL_ALREADY_PENDING";

    public const string RequestNotFound =
        "EXECUTION.COMPLETION_APPROVAL_NOT_FOUND";

    public const string RequestNotPending =
        "EXECUTION.COMPLETION_APPROVAL_NOT_PENDING";
}
