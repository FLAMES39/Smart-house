using SmartHouse.Modules.Execution.Models;
using SmartHouse.Modules.Execution.Readiness;

namespace SmartHouse.Modules.Execution.Policies;

public static class LifecycleDependencyParser
{
    public static TaskDependencyParseResult Parse(string? value) =>
        TaskDependencyParser.Parse(value);
}
