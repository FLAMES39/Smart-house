namespace SmartHouse.Modules.Execution.Governance.Platform.Constants;

public static class ExecutionGovernanceRights
{
    public const string RightCode = "executiongovernance";
    public const string View = "View";
    public const string Operate = "Operate";
    public const string Repair = "Repair";
    public const string Administer = "Administer";
}

public static class WorkflowIntegrityIssueTypes
{
    public const string MissingPendingApproval = "MissingPendingApproval";
    public const string OrphanPendingApproval = "OrphanPendingApproval";
    public const string DuplicatePendingApproval = "DuplicatePendingApproval";
    public const string RoleMismatch = "RoleMismatch";
    public const string WorkflowMismatch = "WorkflowMismatch";
    public const string MissingWorkflow = "MissingWorkflow";
    public const string InactiveWorkflow = "InactiveWorkflow";
    public const string MissingRole = "MissingRole";
    public const string RoleWithoutActiveUsers = "RoleWithoutActiveUsers";
    public const string StaleExecutionVersion = "StaleExecutionVersion";
    public const string TerminalRequestHasPendingApproval = "TerminalRequestHasPendingApproval";
    public const string PendingRequestHasNullActiveKey = "PendingRequestHasNullActiveKey";
}

public static class GovernanceStatuses
{
    public const string Open = "Open";
    public const string Acknowledged = "Acknowledged";
    public const string Resolved = "Resolved";
    public const string Ignored = "Ignored";
    public const string Pending = "Pending";
    public const string Active = "Active";
    public const string Completed = "Completed";
    public const string Failed = "Failed";
    public const string Warning = "Warning";
    public const string Breached = "Breached";
}
