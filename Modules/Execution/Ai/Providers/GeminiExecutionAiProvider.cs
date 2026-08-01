using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Ai.Constants;
using SmartHouse.Modules.Execution.Ai.Interfaces;
using SmartHouse.Modules.Execution.Ai.Models;
using SmartHouse.Modules.Execution.Ai.Options;
using System.Net;
using System.Text;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace SmartHouse.Modules.Execution.Ai.Providers;

public sealed class GeminiExecutionAiProvider
    : IExecutionAiProvider
{
    private static readonly JsonSerializerOptions JsonOptions =
        new(JsonSerializerDefaults.Web)
        {
            PropertyNameCaseInsensitive = true,
            DefaultIgnoreCondition =
                JsonIgnoreCondition.WhenWritingNull
        };

    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ExecutionAiOptions _options;
    private readonly ILogger<GeminiExecutionAiProvider> _logger;

    public GeminiExecutionAiProvider(
        HttpClient httpClient,
        IConfiguration configuration,
        IOptions<ExecutionAiOptions> options,
        ILogger<GeminiExecutionAiProvider> logger)
    {
        _httpClient = httpClient ??
            throw new ArgumentNullException(nameof(httpClient));

        _configuration = configuration ??
            throw new ArgumentNullException(nameof(configuration));

        _options = options?.Value ??
            throw new ArgumentNullException(nameof(options));

        _logger = logger ??
            throw new ArgumentNullException(nameof(logger));
    }

    public async Task<ExecutionAiProviderResponse>
        GenerateAssessmentAsync(
            ExecutionAiProviderRequest request,
            CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(request);

        var model = ResolveModel();
        var endpoint = ResolveEndpoint();
        var apiKey = ResolveApiKey();

        if (!_options.Enabled)
        {
            return ExecutionAiProviderResponse.Failure(
                ExecutionAiProviderCodes.Gemini,
                model,
                "EXECUTION_AI.DISABLED",
                "Execution AI is disabled.");
        }

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return ExecutionAiProviderResponse.Failure(
                ExecutionAiProviderCodes.Gemini,
                model,
                "EXECUTION_AI.NOT_CONFIGURED",
                "The Gemini provider is not configured.");
        }

        var requestId = request.RequestId == Guid.Empty
            ? Guid.NewGuid()
            : request.RequestId;

        var uri =
            $"{endpoint.TrimEnd('/')}/" +
            $"{Uri.EscapeDataString(model)}:generateContent";

        var requestBody = BuildRequest(request);

        using var message = new HttpRequestMessage(
            HttpMethod.Post,
            uri);

        message.Headers.TryAddWithoutValidation(
            "x-goog-api-key",
            apiKey);

        message.Headers.TryAddWithoutValidation(
            "x-goog-api-client",
            "smarthouse-execution-ai/1.0");

        message.Headers.TryAddWithoutValidation(
            "x-smarthouse-request-id",
            requestId.ToString("D"));

        message.Content = new StringContent(
            JsonSerializer.Serialize(requestBody, JsonOptions),
            Encoding.UTF8,
            "application/json");

        using var timeout =
            CancellationTokenSource.CreateLinkedTokenSource(
                cancellationToken);

        timeout.CancelAfter(
            TimeSpan.FromSeconds(
                Math.Clamp(
                    _options.TimeoutSeconds,
                    5,
                    120)));

        try
        {
            using var response = await _httpClient.SendAsync(
                message,
                HttpCompletionOption.ResponseHeadersRead,
                timeout.Token);

            var responseBody =
                await response.Content.ReadAsStringAsync(
                    timeout.Token);

            if (!response.IsSuccessStatusCode)
            {
                LogProviderFailure(
                    requestId,
                    response.StatusCode,
                    responseBody);

                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    MapStatusCode(response.StatusCode),
                    BuildSafeProviderMessage(response.StatusCode));
            }

            GeminiGenerateContentResponse? providerResponse;

            try
            {
                providerResponse =
                    JsonSerializer.Deserialize<
                        GeminiGenerateContentResponse>(
                        responseBody,
                        JsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Gemini execution AI response envelope was invalid. " +
                    "RequestId: {RequestId}",
                    requestId);

                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.INVALID_PROVIDER_RESPONSE",
                    "The AI provider returned an invalid response.");
            }

            var candidate =
                providerResponse?.Candidates?.FirstOrDefault();

            if (candidate is null)
            {
                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.EMPTY_PROVIDER_RESPONSE",
                    "The AI provider returned no assessment candidate.");
            }

            if (!string.IsNullOrWhiteSpace(
                    candidate.FinishReason) &&
                !string.Equals(
                    candidate.FinishReason,
                    "STOP",
                    StringComparison.OrdinalIgnoreCase))
            {
                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.INCOMPLETE_PROVIDER_RESPONSE",
                    "The AI provider did not complete the assessment.");
            }

            var generatedText = candidate.Content?.Parts?
                .FirstOrDefault(part =>
                    !string.IsNullOrWhiteSpace(part.Text))
                ?.Text;

            if (string.IsNullOrWhiteSpace(generatedText))
            {
                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.EMPTY_PROVIDER_RESPONSE",
                    "The AI provider returned an empty assessment.");
            }

            ExecutionAiGeneratedAssessment? assessment;

            try
            {
                assessment =
                    JsonSerializer.Deserialize<
                        ExecutionAiGeneratedAssessment>(
                        generatedText,
                        JsonOptions);
            }
            catch (JsonException ex)
            {
                _logger.LogWarning(
                    ex,
                    "Gemini execution AI structured result was invalid. " +
                    "RequestId: {RequestId}",
                    requestId);

                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.INVALID_STRUCTURED_OUTPUT",
                    "The AI assessment failed structured-output " +
                    "validation.");
            }

            if (assessment is null)
            {
                return ExecutionAiProviderResponse.Failure(
                    ExecutionAiProviderCodes.Gemini,
                    model,
                    "EXECUTION_AI.EMPTY_ASSESSMENT",
                    "The AI provider returned no usable assessment.");
            }

            return new ExecutionAiProviderResponse
            {
                Succeeded = true,
                ProviderCode =
                    ExecutionAiProviderCodes.Gemini,
                ModelCode = model,
                Assessment = assessment
            };
        }
        catch (OperationCanceledException)
            when (cancellationToken.IsCancellationRequested)
        {
            throw;
        }
        catch (OperationCanceledException)
        {
            _logger.LogWarning(
                "Gemini execution AI request timed out. " +
                "RequestId: {RequestId}, Model: {Model}",
                requestId,
                model);

            return ExecutionAiProviderResponse.Failure(
                ExecutionAiProviderCodes.Gemini,
                model,
                "EXECUTION_AI.TIMEOUT",
                "The AI provider did not respond within the configured " +
                "time.");
        }
        catch (HttpRequestException ex)
        {
            _logger.LogWarning(
                ex,
                "Gemini execution AI network request failed. " +
                "RequestId: {RequestId}, Model: {Model}",
                requestId,
                model);

            return ExecutionAiProviderResponse.Failure(
                ExecutionAiProviderCodes.Gemini,
                model,
                "EXECUTION_AI.PROVIDER_UNAVAILABLE",
                "The AI provider is temporarily unavailable.");
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Unexpected Gemini execution AI failure. " +
                "RequestId: {RequestId}, Model: {Model}",
                requestId,
                model);

            return ExecutionAiProviderResponse.Failure(
                ExecutionAiProviderCodes.Gemini,
                model,
                "EXECUTION_AI.UNEXPECTED_PROVIDER_FAILURE",
                "The AI provider could not complete the assessment.");
        }
    }

    private GeminiGenerateContentRequest BuildRequest(
        ExecutionAiProviderRequest request)
    {
        var providerEvidence = new
        {
            request.Evidence.EventId,
            request.Evidence.CorrelationId,
            request.Evidence.EventType,
            request.Evidence.EventStatus,
            request.Evidence.AggregateType,
            request.Evidence.AggregateId,
            request.Evidence.SchemaVersion,
            request.Evidence.AttemptCount,
            request.Evidence.MaximumAttempts,
            request.Evidence.OccurredAtUtc,
            request.Evidence.AvailableAtUtc,
            request.Evidence.LastAttemptAtUtc,
            request.Evidence.EventAgeMinutes,
            request.Evidence.LockedUntilUtc,
            request.Evidence.HasActiveEventLease,
            request.Evidence.HasExpiredEventLease,
            request.Evidence.LastErrorCode,
            request.Evidence.LastError,
            request.Evidence.SanitizedPayloadJson,
            request.Evidence.IsKnownEventType,
            request.Evidence.HandlerRegistry,
            request.Evidence.HandlerDeliveries,
            request.Evidence.Operations,
            request.Evidence.Health,
            request.Evidence.CollectionWarnings
        };

        var payload = JsonSerializer.Serialize(
            new
            {
                evidence = providerEvidence,
                deterministicPolicy = request.Policy,
                operationalKnowledge = request.Knowledge
            },
            JsonOptions);

        if (payload.Length >
            _options.MaximumProviderInputCharacters)
        {
            payload = payload[
                .._options.MaximumProviderInputCharacters];
        }

        return new GeminiGenerateContentRequest
        {
            SystemInstruction = new GeminiContent
            {
                Parts =
                [
                    new GeminiPart
                    {
                        Text = BuildSystemPrompt(
                            request.PromptVersion)
                    }
                ]
            },
            Contents =
            [
                new GeminiContent
                {
                    Role = "user",
                    Parts =
                    [
                        new GeminiPart
                        {
                            Text = payload
                        }
                    ]
                }
            ],
            GenerationConfig = new GeminiGenerationConfig
            {
                Temperature = _options.Temperature,
                MaxOutputTokens = Math.Clamp(
                    _options.MaxOutputTokens,
                    500,
                    8000),
                ResponseMimeType = "application/json",
                ResponseSchema =
                    GeminiExecutionAiJsonSchema.Create()
            }
        };
    }

    private static string BuildSystemPrompt(
        string promptVersion) =>
        $$"""
        You are the SmartHouse Execution Operations AI Copilot.

        Prompt version: {{promptVersion}}

        Your role is decision support, diagnosis and investigation guidance.
        You are not an authorization engine and you cannot execute operations.

        NON-NEGOTIABLE RULES:
        1. Use only the supplied evidence, deterministic policy and runbooks.
        2. Never invent handlers, events, deployments, database records,
           completed operations, root causes or business outcomes.
        3. The deterministic policy is authoritative.
        4. Never mark a system operation as recommended when its policy entry
           says IsAllowed=false.
        5. Never recommend replay when no eligible handler delivery exists.
        6. Never recommend lease release while a lease is active.
        7. Never recommend ignore from status alone.
        8. For OUTBOX.NO_HANDLER, prioritize handler registration,
           CanHandle mapping, event-catalogue and deployment checks.
        9. State uncertainty when evidence is incomplete or conflicting.
        10. Do not include secrets, credentials, tokens, connection strings,
            raw personal data or hidden identifiers.
        11. Do not claim an action has succeeded.
        12. Return only JSON matching the supplied response schema.

        ActionCode must be one of:
        Requeue
        ReplayHandler
        ReleaseLease
        Ignore
        Wait
        Investigate
        RepairConfiguration
        Escalate
        ReviewAudit
        NoAction

        EvidenceKeys may only reference evidence keys present in the supplied
        evidence and policy context.
        """;

    private string ResolveModel() =>
        FirstNotBlank(
            _options.Model,
            _configuration["Gemini:Model"],
            "gemini-2.5-flash");

    private string ResolveEndpoint() =>
        FirstNotBlank(
            _options.Endpoint,
            _configuration["Gemini:Endpoint"],
            "https://generativelanguage.googleapis.com/v1beta/models");

    private string? ResolveApiKey() =>
        Environment.GetEnvironmentVariable("GEMINI_API_KEY")
        ?? Environment.GetEnvironmentVariable("GOOGLE_API_KEY")
        ?? _configuration["Gemini:ApiKey"];

    private void LogProviderFailure(
        Guid requestId,
        HttpStatusCode statusCode,
        string responseBody)
    {
        string? providerStatus = null;

        try
        {
            var error = JsonSerializer.Deserialize<
                GeminiErrorEnvelope>(
                responseBody,
                JsonOptions);

            providerStatus = error?.Error?.Status;
        }
        catch (JsonException)
        {
            // Never log the raw provider body.
        }

        _logger.LogWarning(
            "Gemini execution AI request failed. " +
            "RequestId: {RequestId}, StatusCode: {StatusCode}, " +
            "ProviderStatus: {ProviderStatus}",
            requestId,
            (int)statusCode,
            providerStatus ?? "Unknown");
    }

    private static string MapStatusCode(
        HttpStatusCode statusCode) =>
        statusCode switch
        {
            HttpStatusCode.BadRequest =>
                "EXECUTION_AI.INVALID_PROVIDER_REQUEST",

            HttpStatusCode.Unauthorized or
            HttpStatusCode.Forbidden =>
                "EXECUTION_AI.PROVIDER_AUTHENTICATION_FAILED",

            HttpStatusCode.TooManyRequests =>
                "EXECUTION_AI.RATE_LIMITED",

            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.BadGateway or
            HttpStatusCode.GatewayTimeout =>
                "EXECUTION_AI.PROVIDER_UNAVAILABLE",

            _ => "EXECUTION_AI.PROVIDER_FAILURE"
        };

    private static string BuildSafeProviderMessage(
        HttpStatusCode statusCode) =>
        statusCode switch
        {
            HttpStatusCode.TooManyRequests =>
                "The AI provider is temporarily rate limited.",

            HttpStatusCode.Unauthorized or
            HttpStatusCode.Forbidden =>
                "The AI provider configuration was rejected.",

            HttpStatusCode.ServiceUnavailable or
            HttpStatusCode.BadGateway or
            HttpStatusCode.GatewayTimeout =>
                "The AI provider is temporarily unavailable.",

            _ => "The AI provider could not complete the assessment."
        };

    private static string FirstNotBlank(
        params string?[] values) =>
        values.First(value =>
            !string.IsNullOrWhiteSpace(value))!.Trim();

    private sealed class GeminiGenerateContentRequest
    {
        [JsonPropertyName("systemInstruction")]
        public GeminiContent SystemInstruction { get; init; } =
            new();

        [JsonPropertyName("contents")]
        public IReadOnlyList<GeminiContent> Contents { get; init; } =
            [];

        [JsonPropertyName("generationConfig")]
        public GeminiGenerationConfig GenerationConfig { get; init; } =
            new();
    }

    private sealed class GeminiGenerationConfig
    {
        [JsonPropertyName("temperature")]
        [JsonIgnore(Condition =
            JsonIgnoreCondition.WhenWritingNull)]
        public double? Temperature { get; init; }

        [JsonPropertyName("maxOutputTokens")]
        public int MaxOutputTokens { get; init; }

        [JsonPropertyName("responseMimeType")]
        public string ResponseMimeType { get; init; } =
            "application/json";

        [JsonPropertyName("responseSchema")]
        public object ResponseSchema { get; init; } =
            new();
    }

    private sealed class GeminiGenerateContentResponse
    {
        [JsonPropertyName("candidates")]
        public IReadOnlyList<GeminiCandidate>? Candidates
        {
            get;
            init;
        }
    }

    private sealed class GeminiCandidate
    {
        [JsonPropertyName("content")]
        public GeminiContent? Content { get; init; }

        [JsonPropertyName("finishReason")]
        public string? FinishReason { get; init; }
    }

    private sealed class GeminiContent
    {
        [JsonPropertyName("role")]
        [JsonIgnore(Condition =
            JsonIgnoreCondition.WhenWritingNull)]
        public string? Role { get; init; }

        [JsonPropertyName("parts")]
        public IReadOnlyList<GeminiPart> Parts { get; init; } =
            [];
    }

    private sealed class GeminiPart
    {
        [JsonPropertyName("text")]
        public string Text { get; init; } = string.Empty;
    }

    private sealed class GeminiErrorEnvelope
    {
        [JsonPropertyName("error")]
        public GeminiProviderError? Error { get; init; }
    }

    private sealed class GeminiProviderError
    {
        [JsonPropertyName("status")]
        public string? Status { get; init; }
    }
}

internal static class GeminiExecutionAiJsonSchema
{
    public static object Create() =>
        new
        {
            type = "OBJECT",
            required = new[]
            {
                "primaryDiagnosis",
                "summary",
                "confidenceScore",
                "confidenceRationale",
                "likelyCauses",
                "investigationSteps",
                "recommendations",
                "uncertainties",
                "escalationConditions"
            },
            properties = new
            {
                primaryDiagnosis = String(500),
                summary = String(1500),
                confidenceScore = new
                {
                    type = "NUMBER",
                    minimum = 0,
                    maximum = 1
                },
                confidenceRationale = String(1000),
                likelyCauses = Array(
                    new
                    {
                        type = "OBJECT",
                        required = new[]
                        {
                            "title",
                            "explanation",
                            "evidenceKeys"
                        },
                        properties = new
                        {
                            title = String(200),
                            explanation = String(700),
                            evidenceKeys = Array(String(100), 8)
                        }
                    },
                    8),
                investigationSteps = Array(
                    new
                    {
                        type = "OBJECT",
                        required = new[]
                        {
                            "sequence",
                            "title",
                            "instruction",
                            "expectedEvidence",
                            "stopCondition"
                        },
                        properties = new
                        {
                            sequence = new
                            {
                                type = "INTEGER",
                                minimum = 1,
                                maximum = 20
                            },
                            title = String(200),
                            instruction = String(900),
                            expectedEvidence = String(500),
                            stopCondition = String(500)
                        }
                    },
                    10),
                recommendations = Array(
                    new
                    {
                        type = "OBJECT",
                        required = new[]
                        {
                            "code",
                            "title",
                            "description",
                            "category",
                            "priority",
                            "riskLevel",
                            "actionCode",
                            "recommended",
                            "reason",
                            "expectedOutcome",
                            "preconditions",
                            "evidenceKeys"
                        },
                        properties = new
                        {
                            code = String(100),
                            title = String(200),
                            description = String(800),
                            category = String(100),
                            priority = new
                            {
                                type = "INTEGER",
                                minimum = 1,
                                maximum = 100
                            },
                            riskLevel = String(40),
                            actionCode = new
                            {
                                type = "STRING",
                                @enum = new[]
                                {
                                    "Requeue",
                                    "ReplayHandler",
                                    "ReleaseLease",
                                    "Ignore",
                                    "Wait",
                                    "Investigate",
                                    "RepairConfiguration",
                                    "Escalate",
                                    "ReviewAudit",
                                    "NoAction"
                                }
                            },
                            recommended = new
                            {
                                type = "BOOLEAN"
                            },
                            reason = String(700),
                            expectedOutcome = String(700),
                            preconditions = Array(
                                String(300),
                                8),
                            evidenceKeys = Array(
                                String(100),
                                10)
                        }
                    },
                    10),
                uncertainties = Array(String(500), 10),
                escalationConditions = Array(String(500), 10)
            }
        };

    private static object String(int maximumLength) =>
        new
        {
            type = "STRING",
            maxLength = maximumLength
        };

    private static object Array(
        object items,
        int maximumItems) =>
        new
        {
            type = "ARRAY",
            items,
            maxItems = maximumItems
        };
}