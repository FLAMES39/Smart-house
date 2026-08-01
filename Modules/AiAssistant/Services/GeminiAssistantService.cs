using Microsoft.AspNetCore.Http;
using SmartHouse.Modules.AiAssistant.Dtos;
using SmartHouse.Modules.AiAssistant.Interfaces;
using System.Net;
using System.Text;
using System.Text.Json;

namespace SmartHouse.Modules.AiAssistant.Services;

public sealed class GeminiAssistantService : IAiAssistantService
{
    private readonly HttpClient _httpClient;
    private readonly IConfiguration _configuration;
    private readonly ILogger<GeminiAssistantService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public GeminiAssistantService(
        HttpClient httpClient,
        IConfiguration configuration,
        ILogger<GeminiAssistantService> logger)
    {
        _httpClient = httpClient;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<AiAssistantResponse> AskAsync(
        AiAssistantRequest request,
        CancellationToken cancellationToken = default)
    {
        if (request is null)
            return AiAssistantResponse.Failed("I could not read your request.");

        if (string.IsNullOrWhiteSpace(request.Message))
            return AiAssistantResponse.Failed("Please type your question first.");

        var apiKey = GetApiKey();
        var model = _configuration["Gemini:Model"] ?? "gemini-2.5-flash";
        var baseUrl = _configuration["Gemini:Endpoint"]
                      ?? "https://generativelanguage.googleapis.com/v1beta/models";

        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return AiAssistantResponse.Failed(
                "SmartMinds AI is not configured. Please add the Gemini API key on the server.");
        }

        try
        {
            var url =
                $"{baseUrl.TrimEnd('/')}/{Uri.EscapeDataString(model)}:generateContent?key={WebUtility.UrlEncode(apiKey)}";

            var payload = BuildGeminiRequest(request);

            using var httpRequest = new HttpRequestMessage(HttpMethod.Post, url)
            {
                Content = new StringContent(
                    JsonSerializer.Serialize(payload, JsonOptions),
                    Encoding.UTF8,
                    "application/json")
            };

            using var response = await _httpClient.SendAsync(
                httpRequest,
                cancellationToken);

            var responseBody = await response.Content.ReadAsStringAsync(cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "Gemini assistant request failed. StatusCode: {StatusCode}, Body: {Body}",
                    response.StatusCode,
                    responseBody);

                return BuildGeminiErrorResponse(response.StatusCode, responseBody);
            }

            var geminiResponse = JsonSerializer.Deserialize<GeminiGenerateContentResponse>(
                responseBody,
                JsonOptions);

            var text = geminiResponse?
                .Candidates?
                .FirstOrDefault()?
                .Content?
                .Parts?
                .FirstOrDefault(x => !string.IsNullOrWhiteSpace(x.Text))?
                .Text;

            if (string.IsNullOrWhiteSpace(text))
                return AiAssistantResponse.Failed("SmartMinds AI did not return a response.");

            return ParseAssistantResponse(text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "Gemini assistant request failed.");

            return AiAssistantResponse.Failed(
                $"SmartMinds AI could not process the request right now. Error: {ex.Message}");
        }
    }

    private string? GetApiKey()
    {
        return Environment.GetEnvironmentVariable("GEMINI_API_KEY")
               ?? _configuration["Gemini:ApiKey"];
    }

    private static object BuildGeminiRequest(AiAssistantRequest request)
    {
        var contents = new List<object>();

        foreach (var item in request.History.TakeLast(8))
        {
            if (string.IsNullOrWhiteSpace(item.Content))
                continue;

            contents.Add(new
            {
                role = string.Equals(item.Role, "assistant", StringComparison.OrdinalIgnoreCase)
                    ? "model"
                    : "user",
                parts = new[]
                {
                    new { text = item.Content.Trim() }
                }
            });
        }

        contents.Add(new
        {
            role = "user",
            parts = new[]
            {
                new { text = request.Message.Trim() }
            }
        });

        return new
        {
            systemInstruction = new
            {
                parts = new[]
                {
                    new { text = BuildSystemPrompt(request) }
                }
            },
            contents,
            generationConfig = new
            {
                temperature = 0.35,
                topP = 0.9,
                maxOutputTokens = 900,
                responseMimeType = "application/json"
            }
        };
    }

    private static string BuildSystemPrompt(AiAssistantRequest request)
    {
        return $$"""
            You are SmartMinds AI Assistant.

            You are an intelligent assistant inside the SmartMinds Project Management System.

            Your job has TWO main purposes:

            1. SmartMinds System Help
            - Help users navigate the SmartMinds system.
            - Explain how to use modules and features.
            - Suggest the correct page or route when useful.
            - Help users understand dashboard figures, notifications, projects, tasks, resources, approvals, and reports.

            2. General AI Help
            - Answer general questions.
            - Explain programming concepts such as C#, Blazor, SQL, APIs, services, interfaces, DTOs, and databases.
            - Help users draft emails, notifications, SMS messages, announcements, reports, and professional messages.
            - Help users rewrite text clearly and professionally.
            - Help users troubleshoot errors.
            - Help users plan work, understand concepts, and improve productivity.

            Current route:
            {{request.CurrentRoute ?? "Unknown"}}

            Current page:
            {{request.CurrentPageTitle ?? "Unknown"}}

            SmartMinds modules:
            - Dashboard: project performance, budget, costs, progress, task completion, resource workload.
            - Projects: create, edit, and manage projects.
            - Tasks: create tasks, assign task details, manage task progress.
            - Resources: create and manage resources.
            - Resource Allocation: allocate resources to tasks and projects.
            - Progress Tracking: track work progress.
            - Progress Reporting: review progress reports.
            - Approvals & Workflow: approve and review workflow items.
            - Realtime Notifications: send notices, emails, SMS, and resource conversations.
            - Document Sharing: share project documents.
            - Comments and Discussions: project discussions.
            - Custom Integration: integrations and system connections.

            Rules:
            - If the question is about SmartMinds, answer as a SmartMinds system guide.
            - If the question is general, answer it normally and clearly.
            - If the user asks for an email/message/notification draft, write it professionally.
            - If the user asks about code, explain accurately and simply.
            - If navigation is useful, include an action.
            - Do not invent database records.
            - Do not claim a system action was completed unless the system actually performed it.
            - Keep answers helpful, clear, and practical.

            Return ONLY valid JSON in this exact format:
            {
              "reply": "message to show user",
              "actions": [
                {
                  "label": "Open Projects",
                  "route": "/projects",
                  "iconCss": "fa-solid fa-folder-open"
                }
              ]
            }

            If no action is needed, return:
            {
              "reply": "message to show user",
              "actions": []
            }

            Valid SmartMinds routes:
            /mainscreen
            /projects
            /tasks
            /resources
            /resourceallocation
            /progress-tracking
            /progress-reporting
            /project-notifications
            /document-sharing
            /comments-discussions
            /custom-integration
    """;
    }

    private static AiAssistantResponse BuildGeminiErrorResponse(HttpStatusCode statusCode,string responseBody)
    {
        if (statusCode is HttpStatusCode.Unauthorized or HttpStatusCode.Forbidden)
        {
            return AiAssistantResponse.Failed(
                "SmartMinds AI could not authenticate with Gemini. Please confirm the Gemini API key is correct.");
        }
        if ((int)statusCode == 429)
        {
            return AiAssistantResponse.Failed(
                "SmartMinds AI is temporarily unavailable because the Gemini usage limit has been reached.");
        }
        return AiAssistantResponse.Failed(
            $"SmartMinds AI could not process the request right now. Gemini returned: {statusCode}");
    }

    private static AiAssistantResponse ParseAssistantResponse(string raw)
    {
        try
        {
            var cleaned = raw.Trim();

            if (cleaned.StartsWith("```json", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[7..].Trim();

            if (cleaned.StartsWith("```", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[3..].Trim();

            if (cleaned.EndsWith("```", StringComparison.OrdinalIgnoreCase))
                cleaned = cleaned[..^3].Trim();

            var parsed = JsonSerializer.Deserialize<AiAssistantJsonResult>(
                cleaned,
                JsonOptions);

            if (parsed is null || string.IsNullOrWhiteSpace(parsed.Reply))
                return AiAssistantResponse.Ok(raw);

            return AiAssistantResponse.Ok(
                parsed.Reply,
                parsed.Actions ?? new());
        }
        catch
        {
            return AiAssistantResponse.Ok(raw);
        }
    }

    private sealed class AiAssistantJsonResult
    {
        public string Reply { get; set; } = string.Empty;
        public List<AiAssistantAction>? Actions { get; set; }
    }

    private sealed class GeminiGenerateContentResponse
    {
        public List<GeminiCandidate>? Candidates { get; set; }
    }

    private sealed class GeminiCandidate
    {
        public GeminiContent? Content { get; set; }
    }

    private sealed class GeminiContent
    {
        public List<GeminiPart>? Parts { get; set; }
    }

    private sealed class GeminiPart
    {
        public string? Text { get; set; }
    }
}