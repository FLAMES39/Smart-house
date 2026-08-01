namespace SmartHouse.Modules.Execution.Models
{
    public class TaskReadinessAssessment
    {
        public decimal Score { get; init; }
        public bool IsReady { get; init; }
        public bool HasMandatoryFailure { get; init; }
        public IReadOnlyList<ReadinessDimensionResult> Dimensions { get; init; }
            = Array.Empty<ReadinessDimensionResult>();

        public IReadOnlyList<ExecutionValidationIssue> Issues { get; init; }
            = Array.Empty<ExecutionValidationIssue>();
    }
}
