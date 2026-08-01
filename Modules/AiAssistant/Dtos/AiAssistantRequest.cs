namespace SmartHouse.Modules.AiAssistant.Dtos
{
    public sealed class AiAssistantRequest
    {
        public string Message { get; set; } = string.Empty;
        public string? CurrentRoute { get; set; }
        public string? CurrentPageTitle { get; set; }
        public List<AiAssistantChatMessage> History { get; set; } = new();
    }

    public sealed class AiAssistantChatMessage
    {
        public string Role { get; set; } = "user";
        public string Content { get; set; } = string.Empty;
        public DateTime CreatedAt { get; set; } = DateTime.Now;
    }
}
