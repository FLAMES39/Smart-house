using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Ai.Options;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;

namespace SmartHouse.Modules.Execution.Ai.Services;

public sealed class ExecutionAiEvidenceSanitizer
    : IExecutionAiEvidenceSanitizer
{
    private static readonly HashSet<string> SensitiveNames =
        new(
            new[]
            {
                "password",
                "passwd",
                "passphrase",
                "token",
                "accesstoken",
                "refreshtoken",
                "authorization",
                "apikey",
                "api_key",
                "secret",
                "clientsecret",
                "connectionstring",
                "privatekey",
                "cookie",
                "setcookie",
                "session",
                "sessionid"
            },
            StringComparer.OrdinalIgnoreCase);

    private static readonly Regex AuthorizationPattern =
        new(
            @"(authorization\s*[:=]\s*(?:bearer\s+)?)[^\s,;]+",
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant |
            RegexOptions.Compiled);

    private static readonly Regex PasswordPattern =
        new(
            @"((?:password|passwd|passphrase)\s*[:=]\s*)[^;\s,]+",
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant |
            RegexOptions.Compiled);

    private static readonly Regex ConnectionStringPattern =
        new(
            @"((?:server|host|database|user\s*id|uid|pwd|password)\s*=\s*)[^;]+",
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant |
            RegexOptions.Compiled);

    private static readonly Regex ApiKeyPattern =
        new(
            @"((?:api[_-]?key|client[_-]?secret|access[_-]?token)\s*[:=]\s*)[A-Za-z0-9_\-\.]+",
            RegexOptions.IgnoreCase |
            RegexOptions.CultureInvariant |
            RegexOptions.Compiled);

    private static readonly Regex WindowsPathPattern =
        new(
            @"[A-Za-z]:\\(?:[^\\\r\n]+\\)*[^\\\r\n]*",
            RegexOptions.CultureInvariant |
            RegexOptions.Compiled);

    private readonly ExecutionAiOptions _options;

    public ExecutionAiEvidenceSanitizer(
        IOptions<ExecutionAiOptions> options)
    {
        ArgumentNullException.ThrowIfNull(options);

        _options = options.Value;
    }

    public ExecutionAiEvidencePackage Sanitize(
        ExecutionAiEvidencePackage evidence)
    {
        ArgumentNullException.ThrowIfNull(evidence);

        return evidence with
        {
            DatabaseCode = "[TENANT]",
            RequestedByUserId = "[CURRENT_USER]",

            SanitizedPayloadJson = SanitizeJson(
                evidence.SanitizedPayloadJson,
                _options.MaximumPayloadCharacters),

            LastError = SanitizeText(
                evidence.LastError,
                _options.MaximumErrorCharacters),

            LockedBy = SanitizeWorkerIdentity(
                evidence.LockedBy),

            HandlerDeliveries = evidence.HandlerDeliveries
                .Select(handler => handler with
                {
                    LockedBy = SanitizeWorkerIdentity(
                        handler.LockedBy),

                    Error = SanitizeText(
                        handler.Error,
                        _options.MaximumErrorCharacters)
                })
                .ToArray(),

            Operations = evidence.Operations
                .Select(operation => operation with
                {
                    ActorUserId = "[AUDITED_ACTOR]",

                    Comment = SanitizeText(
                        operation.Comment,
                        1000)
                })
                .ToArray()
        };
    }

    private static string SanitizeJson(
        string? json,
        int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(json))
            return "{}";

        try
        {
            var node = JsonNode.Parse(json);

            if (node is null)
                return "{}";

            RedactNode(node);

            var sanitizedJson = node.ToJsonString(
                new JsonSerializerOptions
                {
                    WriteIndented = false
                });

            return Limit(
                sanitizedJson,
                maximumLength);
        }
        catch (JsonException)
        {
            return
                """
                {
                  "payloadAvailable": false,
                  "reason": "The stored payload is not valid JSON."
                }
                """;
        }
    }

    private static void RedactNode(JsonNode node)
    {
        if (node is JsonObject jsonObject)
        {
            foreach (var property in jsonObject.ToArray())
            {
                var normalizedName =
                    NormalizePropertyName(property.Key);

                if (SensitiveNames.Contains(normalizedName))
                {
                    jsonObject[property.Key] = "[REDACTED]";
                    continue;
                }

                if (property.Value is not null)
                    RedactNode(property.Value);
            }

            return;
        }

        if (node is not JsonArray jsonArray)
            return;

        foreach (var item in jsonArray)
        {
            if (item is not null)
                RedactNode(item);
        }
    }

    private static string NormalizePropertyName(
        string value)
    {
        if (string.IsNullOrWhiteSpace(value))
            return string.Empty;

        return new string(
            value
                .Where(char.IsLetterOrDigit)
                .ToArray());
    }

    private static string? SanitizeWorkerIdentity(
        string? value)
    {
        return string.IsNullOrWhiteSpace(value)
            ? null
            : "[WORKER]";
    }

    private static string? SanitizeText(
        string? value,
        int maximumLength)
    {
        if (string.IsNullOrWhiteSpace(value))
            return null;

        var sanitized = value.Trim();

        sanitized = AuthorizationPattern.Replace(
            sanitized,
            "$1[REDACTED]");

        sanitized = PasswordPattern.Replace(
            sanitized,
            "$1[REDACTED]");

        sanitized = ConnectionStringPattern.Replace(
            sanitized,
            "$1[REDACTED]");

        sanitized = ApiKeyPattern.Replace(
            sanitized,
            "$1[REDACTED]");

        sanitized = WindowsPathPattern.Replace(
            sanitized,
            "[LOCAL_PATH]");

        return Limit(
            sanitized,
            maximumLength);
    }

    private static string Limit(
        string value,
        int maximumLength)
    {
        var safeMaximum = Math.Max(
            100,
            maximumLength);

        if (value.Length <= safeMaximum)
            return value;

        return value[..safeMaximum] +
               "\n[TRUNCATED_BY_EXECUTION_AI]";
    }
}