using Microsoft.JSInterop;
using System.Text.Json;

namespace SmartHouse.Modules.Security.Authentication.State;

public sealed class BrowserAuthTokenStorageService : IAuthTokenStorageService
{
    private const string StorageKey = "smarthouse.auth.tokens";

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true
    };

    private readonly IJSRuntime _jsRuntime;
    private readonly ILogger<BrowserAuthTokenStorageService> _logger;

    public BrowserAuthTokenStorageService(
        IJSRuntime jsRuntime,
        ILogger<BrowserAuthTokenStorageService> logger)
    {
        _jsRuntime = jsRuntime;
        _logger = logger;
    }

    public async Task<AuthTokenStorageModel?> GetAsync(CancellationToken cancellationToken = default)
    {
        try
        {
            var json = await _jsRuntime.InvokeAsync<string?>(
                "localStorage.getItem",
                cancellationToken,
                StorageKey);

            if (string.IsNullOrWhiteSpace(json))
                return null;

            return JsonSerializer.Deserialize<AuthTokenStorageModel>(json, JsonOptions);
        }
        catch (Exception ex)
        {
            _logger.LogWarning(ex, "Failed to read authentication tokens from browser storage.");
            return null;
        }
    }

    public async Task SetAsync(
        AuthTokenStorageModel tokens,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tokens);

        var json = JsonSerializer.Serialize(tokens, JsonOptions);

        await _jsRuntime.InvokeVoidAsync(
            "localStorage.setItem",
            cancellationToken,
            StorageKey,
            json);
    }

    public async Task ClearAsync(CancellationToken cancellationToken = default)
    {
        await _jsRuntime.InvokeVoidAsync(
            "localStorage.removeItem",
            cancellationToken,
            StorageKey);
    }
}