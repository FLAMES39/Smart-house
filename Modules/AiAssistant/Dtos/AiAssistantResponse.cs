namespace SmartHouse.Modules.AiAssistant.Dtos;
public sealed class AiAssistantResponse
{
    public bool Success { get; set; }
    public string Reply { get; set; } = string.Empty;
    public List<AiAssistantAction> Actions { get; set; } = new();

    public static AiAssistantResponse Failed(string message) => new()
    {
        Success = false,
        Reply = message
    };

    public static AiAssistantResponse Ok(string reply, List<AiAssistantAction>? actions = null) => new()
    {
        Success = true,
        Reply = reply,
        Actions = actions ?? new()
    };
}

public sealed class AiAssistantAction
{
    public string Label { get; set; } = string.Empty;
    public string Route { get; set; } = string.Empty;
    public string IconCss { get; set; } = "fa-solid fa-arrow-right";
}