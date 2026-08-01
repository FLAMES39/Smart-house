using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using System.Globalization;
using System.Net;
using System.Text.RegularExpressions;

namespace SmartHouse.Modules.Execution.Integration.Services;

public sealed class ExecutionNotificationTemplateRenderer
    : IExecutionNotificationTemplateRenderer
{
    private static readonly Regex HtmlTagRegex = new(
        "<.*?>",
        RegexOptions.Singleline |
        RegexOptions.CultureInvariant |
        RegexOptions.Compiled,
        TimeSpan.FromSeconds(1));

    public RenderedExecutionNotification Render(
        ExecutionEventData eventData,
        ExecutionIdentityContext identity,
        ExecutionNotificationRecipient recipient,
        ExecutionNotificationPolicy policy)
    {
        var rawSubject =
            policy.SubjectTemplate ??
            eventData.EventType;

        var rawHtml =
            policy.BodyHtmlTemplate ??
            string.Empty;

        var rawPlain =
            policy.BodyPlainTextTemplate ??
            StripHtml(rawHtml);

        var plainTokens = BuildTokens(
            eventData,
            identity,
            recipient,
            htmlEncode: false);

        var htmlTokens = BuildTokens(
            eventData,
            identity,
            recipient,
            htmlEncode: true);

        return new RenderedExecutionNotification
        {
            Subject = Limit(
                Replace(rawSubject, plainTokens),
                300),

            BodyHtml = Replace(
                rawHtml,
                htmlTokens),

            BodyPlainText = Replace(
                rawPlain,
                plainTokens)
        };
    }

    private static IReadOnlyDictionary<string, string>
        BuildTokens(
            ExecutionEventData eventData,
            ExecutionIdentityContext identity,
            ExecutionNotificationRecipient recipient,
            bool htmlEncode)
    {
        string Encode(string? value)
        {
            var normalized = value ?? string.Empty;

            return htmlEncode
                ? WebUtility.HtmlEncode(normalized)
                : normalized;
        }

        return new Dictionary<string, string>(
            StringComparer.OrdinalIgnoreCase)
        {
            ["@EventType"] =
                Encode(eventData.EventType),

            ["@ProjectCode"] =
                Encode(eventData.ProjectCode),

            ["@ProjectName"] =
                Encode(FirstNonEmpty(
                    eventData.ProjectName,
                    eventData.ProjectCode)),

            ["@TaskId"] =
                Encode(eventData.TaskId?.ToString(
                    CultureInfo.InvariantCulture)),

            ["@TaskName"] =
                Encode(FirstNonEmpty(
                    eventData.TaskName,
                    eventData.TaskId.HasValue
                        ? $"Task {eventData.TaskId}"
                        : "Task")),

            ["@ResourceId"] =
                Encode(recipient.ResourceId),

            ["@ResourceName"] =
                Encode(recipient.ResourceName),

            ["@RequestNo"] =
                Encode(eventData.RequestNo),

            ["@WorkflowCode"] =
                Encode(eventData.WorkflowCode),

            ["@CurrentRoleCode"] =
                Encode(eventData.CurrentRoleCode),

            ["@NextRoleCode"] =
                Encode(eventData.NextRoleCode),

            ["@ActorUserId"] =
                Encode(identity.UserId),

            ["@ActorName"] =
                Encode(identity.DisplayName),

            ["@PreviousState"] =
                Encode(eventData.PreviousState),

            ["@CurrentState"] =
                Encode(eventData.CurrentState),

            ["@PreviousProgress"] =
                Encode(eventData.PreviousProgress
                    ?.ToString(
                        "0.####",
                        CultureInfo.InvariantCulture)),

            ["@CurrentProgress"] =
                Encode(eventData.CurrentProgress
                    ?.ToString(
                        "0.####",
                        CultureInfo.InvariantCulture)),

            ["@Reason"] =
                Encode(eventData.Reason),

            ["@Comment"] =
                Encode(eventData.Comment),

            ["@OccurredAtUtc"] =
                Encode(eventData.OccurredAtUtc.ToString(
                    "yyyy-MM-dd HH:mm:ss 'UTC'",
                    CultureInfo.InvariantCulture))
        };
    }

    private static string Replace(
        string template,
        IReadOnlyDictionary<string, string> tokens)
    {
        var value = template;

        foreach (var token in tokens
                     .OrderByDescending(item =>
                         item.Key.Length))
        {
            value = value.Replace(
                token.Key,
                token.Value,
                StringComparison.OrdinalIgnoreCase);
        }

        return value;
    }

    private static string StripHtml(
        string value)
    {
        return WebUtility.HtmlDecode(
                HtmlTagRegex.Replace(
                    value ?? string.Empty,
                    " "))
            .Trim();
    }

    private static string FirstNonEmpty(
        params string?[] values)
    {
        return values
            .FirstOrDefault(value =>
                !string.IsNullOrWhiteSpace(value))
            ?.Trim()
            ?? string.Empty;
    }

    private static string Limit(
        string value,
        int maximum)
    {
        return value.Length <= maximum
            ? value
            : value[..maximum];
    }
}
