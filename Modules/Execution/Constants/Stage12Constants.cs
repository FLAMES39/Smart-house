namespace SmartHouse.Modules.Execution.Constants;

public static class Stage12Constants
{
    public const string TaskRightCode = "taskmanagement";
    public const string ExecutionControlRightCode = "executioncontrol";

    public const string SourceExecution = "Stage12.ExecutionCommandCenter";
    public const string SourceVerification = "Stage12.CompletionVerification";
    public const string SourceReopen = "Stage12.TaskReopen";
    public const string SourceIntelligence = "Stage12.Intelligence";
    public const string SourceModelGovernance = "Stage12.ModelGovernance";
    public const string SourceOperations = "Stage12.Operations";

    public static class Routes
    {
        public const string Execution = "/execution/command-center";
        public const string Verification = "/execution/verification";
        public const string Reopen = "/execution/reopen";
        public const string Intelligence = "/execution/intelligence";
        public const string ModelGovernance = "/execution/model-governance";
        public const string Operations = "/execution/operations";
    }
}
