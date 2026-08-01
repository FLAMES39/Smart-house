namespace SmartHouse.Modules.Execution.Constants;

public static class ModelGovernanceWorkflowCodes
{
    public const string FlowTypeCode = "modelgovernance";
    public const string Module = "ExecutionControl";
    public const string SubModule = "ModelGovernance";
    public const string RightCode = "executioncontrol";

    public const string PendingStatus = "Pending";
    public const string ApprovedStatus = "Approved";
    public const string RejectedStatus = "Rejected";
    public const string ReturnedStatus = "Returned";

    public const string DraftModelStatus = "Draft";
    public const string PendingApprovalModelStatus = "PendingApproval";
    public const string ActiveModelStatus = "Active";
    public const string RejectedModelStatus = "Rejected";
    public const string RetiredModelStatus = "Retired";

    public const string CreatedAction = "Created";
    public const string SubmittedAction = "SubmittedForApproval";
    public const string ApprovedAction = "Approved";
    public const string RejectedAction = "Rejected";
    public const string ReturnedAction = "ReturnedToDraft";
    public const string ActivatedAction = "Activated";

    public static string BuildActiveKey(string modelCode, string version)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(modelCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(version);
        return $"{modelCode.Trim().ToUpperInvariant()}:{version.Trim().ToUpperInvariant()}";
    }
}
