using Microsoft.Extensions.Options;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;
using SmartHouse.Modules.Security.Authentication.Notifications.Options;
using System.Net;
using System.Net.Mail;

namespace SmartHouse.Modules.Security.Authentication.Notifications.Services;

public sealed class GmailSmtpEmailSender : IEmailSender
{
    private readonly GmailSmtpOptions _options;
    private readonly ILogger<GmailSmtpEmailSender> _logger;

    public GmailSmtpEmailSender(
        IOptions<GmailSmtpOptions> options,
        ILogger<GmailSmtpEmailSender> logger)
    {
        _options = options.Value;
        _logger = logger;
        ValidateOptions(_options);
    }

    public async Task<NotificationSendResult> SendAsync(
        EmailMessage message,
        CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(message);

        if (string.IsNullOrWhiteSpace(message.ToEmail))
            return NotificationSendResult.Failed("Recipient email is required.");

        if (string.IsNullOrWhiteSpace(message.Subject))
            return NotificationSendResult.Failed("Email subject is required.");

        if (string.IsNullOrWhiteSpace(message.PlainTextBody) &&
            string.IsNullOrWhiteSpace(message.HtmlBody))
            return NotificationSendResult.Failed("Email body is required.");

        try
        {
            using var mail = new MailMessage
            {
                From = new MailAddress(_options.SenderEmail, _options.SenderName),
                Subject = message.Subject.Trim(),
                Body = string.IsNullOrWhiteSpace(message.HtmlBody)
                    ? message.PlainTextBody
                    : message.HtmlBody,
                IsBodyHtml = !string.IsNullOrWhiteSpace(message.HtmlBody)
            };

            mail.To.Add(new MailAddress(message.ToEmail.Trim(), message.ToName?.Trim()));

            using var smtp = new SmtpClient(_options.Host, _options.Port)
            {
                EnableSsl = _options.EnableSsl,
                Credentials = new NetworkCredential(
                    _options.SenderEmail,
                    _options.AppPassword)
            };

            await smtp.SendMailAsync(mail, cancellationToken);

            _logger.LogInformation(
                "Authentication email sent successfully. Recipient: {Recipient}",
                message.ToEmail);

            return NotificationSendResult.Success();
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Failed to send authentication email. Recipient: {Recipient}",
                message.ToEmail);

            return NotificationSendResult.Failed("Email could not be sent.");
        }
    }

    private static void ValidateOptions(GmailSmtpOptions options)
    {
        if (string.IsNullOrWhiteSpace(options.Host))
            throw new InvalidOperationException("Gmail SMTP host is required.");

        if (options.Port <= 0)
            throw new InvalidOperationException("Gmail SMTP port is invalid.");

        if (string.IsNullOrWhiteSpace(options.SenderEmail))
            throw new InvalidOperationException("Gmail sender email is required.");

        if (string.IsNullOrWhiteSpace(options.AppPassword))
            throw new InvalidOperationException("Gmail app password is required.");
    }
}