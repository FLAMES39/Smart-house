namespace SmartHouse.Modules.Security.Authentication.Notifications.Interface
{
    public interface IUserInvitationService
    {
        Task SendUserInvitationAsync(string userId,string fullName,string email,string tel,string temporaryPassword,CancellationToken cancellationToken = default);
    }
}
