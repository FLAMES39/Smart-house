using Microsoft.Extensions.Options;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Authentication.Notifications.Options;
using System.Net.Http.Headers;
using System.Net.Http.Json;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class SmsSender : ISmsSender
{
    private readonly HttpClient _httpClient;
    private readonly SmsProviderOptions _options;
    private readonly ILogger<SmsSender> _logger;

    public SmsSender(
        HttpClient httpClient,
        IOptions<SmsProviderOptions> options,
        ILogger<SmsSender> logger)
    {
        _httpClient = httpClient ?? throw new ArgumentNullException(nameof(httpClient));
        _options = options.Value;
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));

        ValidateOptions(_options);

        _httpClient.Timeout = TimeSpan.FromSeconds(_options.TimeoutSeconds);
    }

    public async Task<NotificationSendResult> SendAsync(
        SmsMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(message.PhoneNumber))
            return NotificationSendResult.Failed("Phone number is required.");

        if (string.IsNullOrWhiteSpace(message.Message))
            return NotificationSendResult.Failed("SMS message is required.");

        try
        {
            using var request = new HttpRequestMessage(HttpMethod.Post, _options.ApiUrl);

            request.Headers.Authorization = new AuthenticationHeaderValue(
                "Bearer",
                _options.ApiKey);

            request.Content = JsonContent.Create(new
            {
                to = message.PhoneNumber.Trim(),
                message = message.Message.Trim(),
                senderId = _options.SenderId
            });

            using var response = await _httpClient.SendAsync(
                request,
                cancellationToken);

            if (!response.IsSuccessStatusCode)
            {
                _logger.LogWarning(
                    "SMS provider returned failure. Provider: {Provider}. StatusCode: {StatusCode}",
                    _options.ProviderName,
                    response.StatusCode);

                return NotificationSendResult.Failed("SMS could not be sent.");
            }

            _logger.LogInformation(
                "Authentication SMS sent successfully. Recipient: {PhoneNumber}",
                message.PhoneNumber);

            return NotificationSendResult.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to send authentication SMS. Recipient: {PhoneNumber}",
                message.PhoneNumber);

            return NotificationSendResult.Failed("SMS could not be sent.");
        }
    }

    private static void ValidateOptions(SmsProviderOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.ProviderName))
            throw new InvalidOperationException("SMS provider name is required.");

        if (string.IsNullOrWhiteSpace(options.ApiUrl))
            throw new InvalidOperationException("SMS API URL is required.");

        if (string.IsNullOrWhiteSpace(options.ApiKey))
            throw new InvalidOperationException("SMS API key is required.");

        if (options.TimeoutSeconds <= 0)
            throw new InvalidOperationException("SMS timeout must be greater than zero.");
    }
}