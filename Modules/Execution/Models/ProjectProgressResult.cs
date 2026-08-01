namespace SmartHouse.Modules.Execution.Models;

public sealed record ProjectProgressResult
{
    public string ProjectCode { get; init; } = string.Empty;
    public decimal PreviousProgress { get; init; }
    public decimal CurrentProgress { get; init; }
    public int TopLevelTaskCount { get; init; }
}
