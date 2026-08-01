namespace SmartHouse.Modules.Security.Authentication.State;

public interface IAuthTokenStorageService
{
    Task<AuthTokenStorageModel?> GetAsync(CancellationToken cancellationToken = default);
    Task SetAsync(AuthTokenStorageModel tokens,CancellationToken cancellationToken = default);
    Task ClearAsync(CancellationToken cancellationToken = default);
}