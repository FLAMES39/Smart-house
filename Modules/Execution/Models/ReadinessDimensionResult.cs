namespace SmartHouse.Modules.Execution.Models
{
    public class ReadinessDimensionResult
    {
        public string Code { get; init; } = string.Empty;
        public string Name { get; init; } = string.Empty;
        public decimal Weight { get; init; }
        public decimal Score { get; init; }
        public bool Passed { get; init; }
        public bool IsMandatory { get; init; } = true;
        public string Message { get; init; } = string.Empty;
    }
}
