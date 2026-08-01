namespace SmartHouse.Modules.Execution.Models;

public sealed record ParsedTaskDependency
{
    public int TaskId { get; init; }
    public string Code { get; init; } = "FS";
    public int OffsetDays { get; init; }
    // Compatibility for older execution code that reads Offset.
    public int Offset => OffsetDays;
    public string OriginalToken { get; init; } = string.Empty;
}

public sealed record TaskDependencyParseResult
{
    public IReadOnlyList<ParsedTaskDependency>Dependencies{ get; init; }= Array.Empty<ParsedTaskDependency>();
    public IReadOnlyList<string>InvalidTokens{ get; init; }= Array.Empty<string>();
    public bool IsValid => InvalidTokens.Count == 0;
}