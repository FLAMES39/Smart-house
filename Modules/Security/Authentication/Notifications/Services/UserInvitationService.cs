using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class UserInvitationService : IUserInvitationService
{
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly IConfiguration _configuration;
    private readonly ILogger<UserInvitationService> _logger;

    public UserInvitationService(
        IEmailSender emailSender,
        ISmsSender smsSender,
        IConfiguration configuration,
        ILogger<UserInvitationService> logger)
    {
        _emailSender = emailSender;
        _smsSender = smsSender;
        _configuration = configuration;
        _logger = logger;
    }

    public async Task SendUserInvitationAsync(
        string userId,
        string fullName,
        string email,
        string tel,
        string temporaryPassword,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(userId))
            throw new ArgumentException("User ID is required.", nameof(userId));

        if (string.IsNullOrWhiteSpace(email))
            throw new ArgumentException("Email address is required.", nameof(email));

        if (string.IsNullOrWhiteSpace(temporaryPassword))
            throw new ArgumentException("Temporary password is required.", nameof(temporaryPassword));

        var loginUrl =_configuration["LOGIN_URL"] ?? "http://localhost:5054/login";
        var displayName = string.IsNullOrWhiteSpace(fullName) ? userId : fullName.Trim();

        var emailMessage = new EmailMessage
        {
            ToEmail = email.Trim(),
            Subject = "SmartHouse Account Activation",
            HtmlBody = BuildInvitationHtml(displayName, userId, temporaryPassword, loginUrl)
        };

        var emailResult = await _emailSender.SendAsync(emailMessage, cancellationToken);

        if (!emailResult.Succeeded)
        {
            _logger.LogError(
                "Failed to send onboarding invitation email. UserId: {UserId}, Email: {Email}, Error: {Error}",
                userId,
                email,
                emailResult.Message);

            throw new InvalidOperationException(
                $"User was created, but invitation email failed: {emailResult.Message}");
        }

        if (!string.IsNullOrWhiteSpace(tel))
        {
            var smsMessage = new SmsMessage
            {
                PhoneNumber = tel.Trim(),
                Message =
                    $"SmartHouse account created. User ID: {userId}. Temporary Password: {temporaryPassword}. Login: {loginUrl}"
            };

            var smsResult = await _smsSender.SendAsync(smsMessage, cancellationToken);

            if (!smsResult.Succeeded)
            {
                _logger.LogWarning(
                    "Invitation email sent but SMS failed. UserId: {UserId}, Tel: {Tel}, Error: {Error}",
                    userId,
                    tel,
                    smsResult.Message);
            }
        }

        _logger.LogInformation(
            "User onboarding invitation delivered. UserId: {UserId}, Email: {Email}",
            userId,
            email);
    }

    private static string BuildInvitationHtml(string fullName,string userId,string temporaryPassword,string loginUrl)
    {
        return $"""
        <div style="font-family:Segoe UI,Arial,sans-serif;background:#f4f7fb;padding:24px;">
            <div style="max-width:620px;margin:0 auto;background:#ffffff;border-radius:10px;padding:28px;border:1px solid #e5e7eb;">
                <h2 style="margin-top:0;color:#111827;">Welcome to SmartHouse</h2>

                <p>Hello <strong>{System.Net.WebUtility.HtmlEncode(fullName)}</strong>,</p>

                <p>Your SmartHouse account has been created successfully.</p>

                <div style="background:#f9fafb;border:1px solid #e5e7eb;border-radius:8px;padding:16px;margin:18px 0;">
                    <p><strong>User ID:</strong> {System.Net.WebUtility.HtmlEncode(userId)}</p>
                    <p><strong>Temporary Password:</strong> {System.Net.WebUtility.HtmlEncode(temporaryPassword)}</p>
                </div>

                <p>Please login using the temporary password. You will be required to set your own password, then complete your self-onboarding profile.</p>

                <p style="margin:24px 0;">
                    <a href="{loginUrl}"
                       style="background:#28a745;color:#ffffff;padding:12px 18px;text-decoration:none;border-radius:6px;font-weight:700;">
                        Login to SmartHouse
                    </a>
                </p>

                <p style="font-size:13px;color:#64748b;">
                    If the button does not work, open this link: {loginUrl}
                </p>
            </div>
        </div>
        """;
    }
}