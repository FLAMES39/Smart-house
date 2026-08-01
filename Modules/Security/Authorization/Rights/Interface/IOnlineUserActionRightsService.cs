using SmartHouse.Modules.Security.Authorization.Rights.Models;

namespace SmartHouse.Modules.Security.Authorization.Rights.Interface
{
    public interface IOnlineUserActionRightsService
    {
        Task<bool> HasPermissionAsync(string userId,string rightCode,UserAccessRight action,CancellationToken cancellationToken = default);
        Task<string> GetGroupCodeByUserIdAsync(string userId,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<OnlineUserActionRight>> GetRightsByGroupCodeAsync(string groupCode,CancellationToken cancellationToken = default);
        Task<IReadOnlyList<OnlineUserActionRight>> GetRightsByUserIdAsync(string userId,CancellationToken cancellationToken = default);
    }
}
