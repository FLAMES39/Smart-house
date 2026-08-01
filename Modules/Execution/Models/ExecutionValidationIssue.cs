namespace SmartHouse.Modules.Execution.Models;

public sealed record ExecutionValidationIssue
{
    public string Code { get; init; } = string.Empty;
    public string Dimension { get; init; } = string.Empty;
    public string Message { get; init; } = string.Empty;
    public bool IsBlocking { get; init; }
}
