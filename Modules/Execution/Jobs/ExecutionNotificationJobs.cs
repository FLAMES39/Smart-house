using Hangfire;
using Hangfire.States;
using Microsoft.Extensions.Options;
using SmartHouse.Modules.Execution.Integration.Constants;
using SmartHouse.Modules.Execution.Integration.Interfaces;
using SmartHouse.Modules.Execution.Integration.Models;
using SmartHouse.Modules.Execution.Integration.Options;
using SmartHouse.Modules.Security.Authentication.Notifications.Interface;
using SmartHouse.Modules.Security.Authentication.Notifications.Models;

namespace SmartHouse.Modules.Execution.Integration.Jobs;

public sealed class ExecutionNotificationJobQueue
    : IExecutionNotificationJobQueue
{
    private readonly IBackgroundJobClient _jobs;

    public ExecutionNotificationJobQueue(
        IBackgroundJobClient jobs)
    {
        _jobs = jobs
            ?? throw new ArgumentNullException(nameof(jobs));
    }

    public string Enqueue(
        string databaseCode,
        string notificationId,
        string resourceId)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            notificationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            resourceId);

        return _jobs.Create<
            IExecutionNotificationDeliveryJob>(
            job => job.DeliverAsync(
                databaseCode.Trim(),
                notificationId.Trim(),
                resourceId.Trim(),
                CancellationToken.None),
            new EnqueuedState("notifications"));
    }
}

public sealed class ExecutionNotificationDeliveryJob
    : IExecutionNotificationDeliveryJob
{
    private readonly IExecutionIntegrationRepository
        _repository;
    private readonly IEmailSender _emailSender;
    private readonly ISmsSender _smsSender;
    private readonly ExecutionIntegrationOptions _options;
    private readonly ILogger<
        ExecutionNotificationDeliveryJob> _logger;

    public ExecutionNotificationDeliveryJob(
        IExecutionIntegrationRepository repository,
        IEmailSender emailSender,
        ISmsSender smsSender,
        IOptions<ExecutionIntegrationOptions> options,
        ILogger<ExecutionNotificationDeliveryJob> logger)
    {
        _repository = repository;
        _emailSender = emailSender;
        _smsSender = smsSender;
        _options = options.Value;
        _logger = logger;
    }

    [Queue("notifications")]
    [AutomaticRetry(
        Attempts = 10,
        DelaysInSeconds =
            new[]
            {
                30,
                60,
                180,
                300,
                600,
                900,
                1200,
                1800,
                1800,
                1800
            },
        OnAttemptsExceeded =
            AttemptsExceededAction.Fail)]
    public async Task DeliverAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        CancellationToken cancellationToken = default)
    {
        ArgumentException.ThrowIfNullOrWhiteSpace(
            databaseCode);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            notificationId);
        ArgumentException.ThrowIfNullOrWhiteSpace(
            resourceId);

        var bundle =
            await _repository.GetDeliveryBundleAsync(
                databaseCode,
                notificationId,
                resourceId,
                cancellationToken)
            ?? throw new InvalidOperationException(
                $"Execution notification " +
                $"'{notificationId}' for resource " +
                $"'{resourceId}' was not found.");

        var workerId =
            $"{Environment.MachineName}:" +
            $"{Environment.ProcessId}:" +
            $"{Guid.NewGuid():N}";

        var retryableFailures = new List<Exception>();

        foreach (var channel in bundle.Channels.Where(
                     channel =>
                         string.Equals(
                             channel.ProviderCode,
                             ExecutionChannelProviderCodes.Email,
                             StringComparison.OrdinalIgnoreCase) ||
                         string.Equals(
                             channel.ProviderCode,
                             ExecutionChannelProviderCodes.Sms,
                             StringComparison.OrdinalIgnoreCase)))
        {
            cancellationToken.ThrowIfCancellationRequested();

            var lease =
                await _repository.TryAcquireDeliveryAsync(
                    databaseCode,
                    notificationId,
                    resourceId,
                    channel.ChannelCode,
                    channel.ProviderCode,
                    workerId,
                    TimeSpan.FromSeconds(
                        _options.DeliveryLeaseSeconds),
                    cancellationToken);

            if (lease.AlreadyTerminal)
                continue;

            if (lease.Busy || !lease.Acquired)
            {
                retryableFailures.Add(
                    new InvalidOperationException(
                        $"Delivery lease for " +
                        $"'{notificationId}/" +
                        $"{resourceId}/" +
                        $"{channel.ChannelCode}' is " +
                        "currently owned by another " +
                        "worker."));

                continue;
            }

            try
            {
                var delivered =
                    await DeliverChannelWithHeartbeatAsync(
                        databaseCode,
                        notificationId,
                        resourceId,
                        bundle,
                        channel,
                        lease,
                        cancellationToken);

                var status = delivered
                    ? ExecutionNotificationDeliveryStatuses
                        .Delivered
                    : ExecutionNotificationDeliveryStatuses
                        .Skipped;

                await _repository.MarkDeliveryResultAsync(
                    databaseCode,
                    notificationId,
                    resourceId,
                    channel.ChannelCode,
                    lease.LockToken,
                    status,
                    null,
                    null,
                    cancellationToken);

                await _repository
                    .UpdateLegacyNotificationStatusAsync(
                        databaseCode,
                        notificationId,
                        resourceId,
                        channel.ProviderCode,
                        delivered,
                        cancellationToken);
            }
            catch (OperationCanceledException)
                when (cancellationToken
                    .IsCancellationRequested)
            {
                await RecordFailureAsync(
                    databaseCode,
                    notificationId,
                    resourceId,
                    channel,
                    lease,
                    new OperationCanceledException(
                        "Notification delivery was cancelled."),
                    cancellationToken: CancellationToken.None);

                throw;
            }
            catch (Exception ex)
            {
                var terminal =
                    lease.AttemptCount >=
                    _options.MaximumDeliveryAttempts;

                await _repository.MarkDeliveryResultAsync(
                    databaseCode,
                    notificationId,
                    resourceId,
                    channel.ChannelCode,
                    lease.LockToken,
                    terminal
                        ? ExecutionNotificationDeliveryStatuses
                            .DeadLetter
                        : ExecutionNotificationDeliveryStatuses
                            .Retry,
                    ExecutionIntegrationErrorCodes
                        .NotificationDeliveryFailed,
                    ex.ToString(),
                    CancellationToken.None);

                if (terminal)
                {
                    _logger.LogError(
                        ex,
                        "Execution notification channel " +
                        "was dead-lettered. DatabaseCode: " +
                        "{DatabaseCode}, NotificationId: " +
                        "{NotificationId}, ResourceId: " +
                        "{ResourceId}, Channel: {Channel}",
                        databaseCode,
                        notificationId,
                        resourceId,
                        channel.ChannelCode);
                }
                else
                {
                    retryableFailures.Add(ex);
                }
            }
        }

        await _repository.CompleteDispatchWhenTerminalAsync(
            databaseCode,
            notificationId,
            resourceId,
            cancellationToken);

        if (retryableFailures.Count > 0)
        {
            throw new AggregateException(
                $"One or more execution-notification " +
                $"channels failed for '{notificationId}'.",
                retryableFailures);
        }

        _logger.LogInformation(
            "Execution notification delivery completed. " +
            "DatabaseCode: {DatabaseCode}, " +
            "NotificationId: {NotificationId}, " +
            "ResourceId: {ResourceId}",
            databaseCode,
            notificationId,
            resourceId);
    }

    private async Task<bool>
        DeliverChannelWithHeartbeatAsync(
            string databaseCode,
            string notificationId,
            string resourceId,
            ExecutionNotificationDeliveryBundle bundle,
            ExecutionNotificationPolicyChannel channel,
            ExecutionDeliveryLease lease,
            CancellationToken cancellationToken)
    {
        using var deliveryCts =
            CancellationTokenSource
                .CreateLinkedTokenSource(
                    cancellationToken);

        var leaseLost = false;

        var heartbeat = RunDeliveryHeartbeatAsync(
            databaseCode,
            notificationId,
            resourceId,
            channel.ChannelCode,
            lease.LockToken,
            deliveryCts,
            () => leaseLost = true);

        try
        {
            var delivered =
                await DeliverChannelAsync(
                    bundle,
                    channel,
                    deliveryCts.Token);

            if (leaseLost)
            {
                throw new InvalidOperationException(
                    "The notification delivery lease " +
                    "was lost before the provider result " +
                    "could be committed.");
            }

            return delivered;
        }
        finally
        {
            deliveryCts.Cancel();

            try
            {
                await heartbeat;
            }
            catch (OperationCanceledException)
            {
            }
        }
    }

    private async Task RunDeliveryHeartbeatAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        string channelCode,
        Guid lockToken,
        CancellationTokenSource deliveryCts,
        Action onLeaseLost)
    {
        var heartbeatSeconds = Math.Clamp(
            _options.DeliveryLeaseSeconds / 3,
            10,
            60);

        using var timer = new PeriodicTimer(
            TimeSpan.FromSeconds(
                heartbeatSeconds));

        try
        {
            while (await timer.WaitForNextTickAsync(
                       deliveryCts.Token))
            {
                var renewed =
                    await _repository
                        .RenewDeliveryLeaseAsync(
                            databaseCode,
                            notificationId,
                            resourceId,
                            channelCode,
                            lockToken,
                            TimeSpan.FromSeconds(
                                _options
                                    .DeliveryLeaseSeconds),
                            deliveryCts.Token);

                if (renewed)
                    continue;

                onLeaseLost();
                deliveryCts.Cancel();
                return;
            }
        }
        catch (OperationCanceledException)
            when (deliveryCts.IsCancellationRequested)
        {
        }
        catch (Exception ex)
        {
            _logger.LogError(
                ex,
                "Execution notification delivery " +
                "heartbeat failed. DatabaseCode: " +
                "{DatabaseCode}, NotificationId: " +
                "{NotificationId}, ResourceId: " +
                "{ResourceId}, Channel: {Channel}",
                databaseCode,
                notificationId,
                resourceId,
                channelCode);

            onLeaseLost();
            deliveryCts.Cancel();
        }
    }

    private async Task<bool> DeliverChannelAsync(
        ExecutionNotificationDeliveryBundle bundle,
        ExecutionNotificationPolicyChannel channel,
        CancellationToken cancellationToken)
    {
        if (string.Equals(
                channel.ProviderCode,
                ExecutionChannelProviderCodes.Email,
                StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(bundle.Email))
            {
                if (channel.IsRequired)
                {
                    throw new InvalidOperationException(
                        "A required email channel has no " +
                        "recipient email address.");
                }

                return false;
            }

            var result = await _emailSender.SendAsync(
                new EmailMessage
                {
                    ToEmail = bundle.Email.Trim(),
                    Subject = bundle.Subject,
                    HtmlBody = bundle.BodyHtml,
                    PlainTextBody =
                        bundle.BodyPlainText
                },
                cancellationToken);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            return true;
        }

        if (string.Equals(
                channel.ProviderCode,
                ExecutionChannelProviderCodes.Sms,
                StringComparison.OrdinalIgnoreCase))
        {
            if (string.IsNullOrWhiteSpace(
                    bundle.PhoneNo))
            {
                if (channel.IsRequired)
                {
                    throw new InvalidOperationException(
                        "A required SMS channel has no " +
                        "recipient phone number.");
                }

                return false;
            }

            var message = bundle.BodyPlainText;

            if (message.Length > 500)
                message = message[..500];

            var result = await _smsSender.SendAsync(
                new SmsMessage
                {
                    PhoneNumber =
                        bundle.PhoneNo.Trim(),
                    Message = message
                },
                cancellationToken);

            if (!result.Succeeded)
            {
                throw new InvalidOperationException(
                    result.Message);
            }

            return true;
        }

        if (channel.IsRequired)
        {
            throw new InvalidOperationException(
                $"Required provider " +
                $"'{channel.ProviderCode}' is not " +
                "implemented.");
        }

        return false;
    }

    private Task RecordFailureAsync(
        string databaseCode,
        string notificationId,
        string resourceId,
        ExecutionNotificationPolicyChannel channel,
        ExecutionDeliveryLease lease,
        Exception exception,
        CancellationToken cancellationToken)
    {
        return _repository.MarkDeliveryResultAsync(
            databaseCode,
            notificationId,
            resourceId,
            channel.ChannelCode,
            lease.LockToken,
            ExecutionNotificationDeliveryStatuses.Retry,
            ExecutionIntegrationErrorCodes
                .NotificationDeliveryFailed,
            exception.ToString(),
            cancellationToken);
    }
}
