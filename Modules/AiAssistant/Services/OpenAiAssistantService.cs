using OpenAI.Chat;
using SmartHouse.Modules.AiAssistant.Dtos;
using SmartHouse.Modules.AiAssistant.Interfaces;
using System.Text.Json;

namespace SmartHouse.Modules.AiAssistant.Services;

public sealed class OpenAiAssistantService : IAiAssistantService
{
    private readonly IConfiguration _configuration;
    private readonly ILogger<OpenAiAssistantService> _logger;

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    public OpenAiAssistantService(
        IConfiguration configuration,
        ILogger<OpenAiAssistantService> logger)
    {
        _configuration = configuration;
        _logger = logger;
    }

    public async Task<AiAssistantResponse> AskAsync(AiAssistantRequest request,CancellationToken cancellationToken = default)
    {
        if (request is null)
            return AiAssistantResponse.Failed("I could not read your request.");

        if (string.IsNullOrWhiteSpace(request.Message))
            return AiAssistantResponse.Failed("Please type your question first.");

        var apiKey = GetApiKey();
        var model = _configuration["OpenAI:Model"] ?? "gpt-4.1-mini";
        if (string.IsNullOrWhiteSpace(apiKey))
        {
            return AiAssistantResponse.Failed(
                "AI assistant is not configured. Please add the OpenAI API key on the server.");
        }

        try
        {
            var client = new ChatClient(model, apiKey);

            var messages = BuildMessages(request);

            var completion = await client.CompleteChatAsync(
                messages,
                cancellationToken: cancellationToken);

            var text = completion.Value.Content.FirstOrDefault()?.Text;

            if (string.IsNullOrWhiteSpace(text))
                return AiAssistantResponse.Failed("The AI assistant did not return a response.");

            return ParseResponse(text);
        }
        catch (Exception ex)
        {
            _logger.LogError(ex, "AI assistant request failed.");

            return AiAssistantResponse.Failed(
                "I could not process the request right now. Please try again.");
        }
    }


    private string? GetApiKey()
    {
        return Environment.GetEnvironmentVariable("OPENAI_API_KEY")
               ?? _configuration["OpenAI:ApiKey"];
    }
    private static List<ChatMessage> BuildMessages(AiAssistantRequest request)
    {
        var messages = new List<ChatMessage>
        {
            new SystemChatMessage(BuildSystemPrompt(request))
        };

        foreach (var item in request.History.TakeLast(8))
        {
            if (string.Equals(item.Role, "assistant", StringComparison.OrdinalIgnoreCase))
                messages.Add(new AssistantChatMessage(item.Content));
            else
                messages.Add(new UserChatMessage(item.Content));
        }

        messages.Add(new UserChatMessage(request.Message.Trim()));

        return messages;
    }

    private static string BuildSystemPrompt(AiAssistantRequest request)
    {
        return $$"""
        You are SmartMinds AI Assistant.

        You help users navigate and understand the SmartMinds Project Management System.

        Current route:
        {{request.CurrentRoute ?? "Unknown"}}

        Current page:
        {{request.CurrentPageTitle ?? "Unknown"}}

        System modules:
        - Dashboard: project performance, budget, cost, progress, task completion, resource workload.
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

        Your behavior:
        - Give clear, direct, professional guidance.
        - If the user asks where to go, suggest the exact module route.
        - If the user asks how to perform an action, give numbered steps.
        - If a navigation action is useful, include it in actions.
        - Do not invent database records.
        - Do not claim an action has been completed unless the system actually did it.
        - Keep replies concise but helpful.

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

        Valid routes:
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

    private static AiAssistantResponse ParseResponse(string raw)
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
}