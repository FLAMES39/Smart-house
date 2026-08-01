using SmartHouse.Modules.AiAssistant.Dtos;

namespace SmartHouse.Modules.AiAssistant.Interfaces
{
    public interface IAiAssistantService
    {
        Task<AiAssistantResponse> AskAsync(AiAssistantRequest request,CancellationToken cancellationToken = default);
    }
}
