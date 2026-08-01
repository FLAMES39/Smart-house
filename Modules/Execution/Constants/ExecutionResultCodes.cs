namespace SmartHouse.Modules.Execution.Constants;

public static class ExecutionResultCodes
{
    public const string Succeeded = "EXECUTION.SUCCEEDED";
    public const string InvalidCommand = "EXECUTION.INVALID_COMMAND";
    public const string NotAuthenticated = "EXECUTION.NOT_AUTHENTICATED";
    public const string ProjectRequired = "EXECUTION.PROJECT_REQUIRED";
    public const string AccessDenied = "EXECUTION.ACCESS_DENIED";
    public const string TaskNotFound = "EXECUTION.TASK_NOT_FOUND";
    public const string ExecutionStateMissing = "EXECUTION.STATE_MISSING";
    public const string InvalidState = "EXECUTION.INVALID_STATE";
    public const string ConcurrencyConflict = "EXECUTION.CONCURRENCY_CONFLICT";
    public const string ReadinessFailed = "EXECUTION.READINESS_FAILED";
    public const string ProgressPolicyFailed = "EXECUTION.PROGRESS_POLICY_FAILED";
    public const string VerificationPolicyFailed = "EXECUTION.VERIFICATION_POLICY_FAILED";
    public const string VerificationSubmissionNotFound = "EXECUTION.VERIFICATION_SUBMISSION_NOT_FOUND";
    public const string ReworkReasonRequired = "EXECUTION.REWORK_REASON_REQUIRED";
    public const string DecisionCommentRequired = "EXECUTION.DECISION_COMMENT_REQUIRED";
    public const string ParentTaskProtected = "EXECUTION.PARENT_TASK_PROTECTED";
    public const string HierarchyInvalid = "EXECUTION.HIERARCHY_INVALID";
    public const string CommandInProgress = "EXECUTION.COMMAND_IN_PROGRESS";
    public const string UnexpectedFailure = "EXECUTION.UNEXPECTED_FAILURE";

    public const string ReasonRequired = "EXECUTION.REASON_REQUIRED";
    public const string CommentRequired = "EXECUTION.COMMENT_REQUIRED";
    public const string ResolutionRequired = "EXECUTION.RESOLUTION_REQUIRED";
    public const string PreviousStateMissing = "EXECUTION.PREVIOUS_STATE_MISSING";
    public const string ActiveAssignmentRequired = "EXECUTION.ACTIVE_ASSIGNMENT_REQUIRED";
    public const string DependencyBlocked = "EXECUTION.DEPENDENCY_BLOCKED";

    public const string WorkflowNotConfigured = "EXECUTION.WORKFLOW_NOT_CONFIGURED";
    public const string ReopenRequestAlreadyPending = "EXECUTION.REOPEN_ALREADY_PENDING";
    public const string ReopenRequestNotFound = "EXECUTION.REOPEN_REQUEST_NOT_FOUND";
    public const string ReopenRequestNotPending = "EXECUTION.REOPEN_REQUEST_NOT_PENDING";
    public const string NotCurrentWorkflowApprover = "EXECUTION.NOT_CURRENT_WORKFLOW_APPROVER";
}
