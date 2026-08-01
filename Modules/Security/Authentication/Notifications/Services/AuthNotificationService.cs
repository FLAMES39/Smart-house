using SmartHouse.Modules.Security.Authentication.Models;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class AuthNotificationService : IAuthNotificationService
{
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ILogger<AuthNotificationService> _logger;

    public AuthNotificationService(
        IEmailSender emailSender,
        ISmsSender smsSender,
        ILogger<AuthNotificationService> logger)
    {
        _emailSender = emailSender ?? throw new ArgumentNullException(nameof(emailSender));
        _smsSender = smsSender ?? throw new ArgumentNullException(nameof(smsSender));
        _logger = logger ?? throw new ArgumentNullException(nameof(logger));
    }

    public async Task SendPasswordResetOtpAsync(
        ApplicationUser user,
        string otp,
        int expiryMinutes,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(user);

        if (string.IsNullOrWhiteSpace(otp))
            throw new ArgumentException("OTP is required.", nameof(otp));

        var emailMessage = new EmailMessage
        {
            ToEmail = user.Email,
            ToName = user.FullName,
            Subject = "SmartHouse Password Reset OTP",
            PlainTextBody =
                $"Your SmartHouse password reset OTP is {otp}. It expires in {expiryMinutes} minutes. If you did not request this, ignore this message.",
            HtmlBody = $"""
                <p>Hello {System.Net.WebUtility.HtmlEncode(user.FullName)},</p>
                <p>Your SmartHouse password reset OTP is:</p>
                <h2>{System.Net.WebUtility.HtmlEncode(otp)}</h2>
                <p>This OTP expires in {expiryMinutes} minutes.</p>
                <p>If you did not request this, ignore this message.</p>
                """
        };

        var smsMessage = new SmsMessage
        {
            PhoneNumber = user.tel,
            Message = $"Your SmartHouse password reset OTP is {otp}. It expires in {expiryMinutes} minutes."
        };

        var emailResult = await _emailSender.SendAsync(emailMessage, cancellationToken);

        NotificationSendResult smsResult = NotificationSendResult.Failed("Phone number missing.");

        if (!string.IsNullOrWhiteSpace(user.tel))
        {
            smsResult = await _smsSender.SendAsync(smsMessage, cancellationToken);
        }

        if (!emailResult.Succeeded && !smsResult.Succeeded)
        {
            _logger.LogError(
                "Password reset OTP delivery failed by both email and SMS. UserId: {UserId}",
                user.UserId);

            throw new InvalidOperationException("Password reset OTP could not be delivered.");
        }
    }
}