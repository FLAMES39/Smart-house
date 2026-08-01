namespace SmartHouse.Modules.Execution.Models;

public sealed record LifecycleDependencyDefinition(
    int TaskId,
    string Code,
    int Offset);

public sealed record LifecycleDependencyParseResult
{
    public IReadOnlyList<LifecycleDependencyDefinition>
        Dependencies
    { get; init; }
        = Array.Empty<LifecycleDependencyDefinition>();

    public IReadOnlyList<string>
        InvalidTokens
    { get; init; }
        = Array.Empty<string>();

    public bool IsValid => InvalidTokens.Count == 0;
}