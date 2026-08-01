using SmartHouse.Modules.Execution.Models;
using System.Globalization;
using System.Text.RegularExpressions;

namespace SmartHouse.Modules.Execution.Readiness;

public static class TaskDependencyParser
{
    private static readonly Regex DependencyPattern = new(
        @"^(?<id>\d+)\s*(?<code>FS|SS|FF|SF)?\s*(?<offset>[+-]\d+)?$",
        RegexOptions.IgnoreCase |
        RegexOptions.CultureInvariant |
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    public static TaskDependencyParseResult Parse(string? value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return new TaskDependencyParseResult();

        var dependencies = new List<ParsedTaskDependency>();
        var invalidTokens = new List<string>();

        foreach (var rawToken in value.Split(
                     [',', ';'],
                     StringSplitOptions.RemoveEmptyEntries |
                     StringSplitOptions.TrimEntries))
        {
            var normalizedToken = rawToken.Trim();

            Match match;

            try
            {
                match = DependencyPattern.Match(normalizedToken);
            }
            catch (RegexMatchTimeoutException)
            {
                invalidTokens.Add(normalizedToken);
                continue;
            }

            if (!match.Success ||
                !int.TryParse(
                    match.Groups["id"].Value,
                    NumberStyles.None,
                    CultureInfo.InvariantCulture,
                    out var taskId) ||
                taskId <= 0)
            {
                invalidTokens.Add(normalizedToken);
                continue;
            }

            var code = match.Groups["code"].Success
                ? match.Groups["code"].Value.ToUpperInvariant()
                : "FS";

            var offsetDays = 0;

            if (match.Groups["offset"].Success &&
                !int.TryParse(
                    match.Groups["offset"].Value,
                    NumberStyles.AllowLeadingSign,
                    CultureInfo.InvariantCulture,
                    out offsetDays))
            {
                invalidTokens.Add(normalizedToken);
                continue;
            }

            dependencies.Add(new ParsedTaskDependency
            {
                TaskId = taskId,
                Code = code,
                OffsetDays = offsetDays,
                OriginalToken = normalizedToken
            });
        }

        return new TaskDependencyParseResult
        {
            Dependencies = dependencies,
            InvalidTokens = invalidTokens
        };
    }
}