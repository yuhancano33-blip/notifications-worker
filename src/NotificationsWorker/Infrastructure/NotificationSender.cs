using Microsoft.Extensions.Options;
using NotificationsWorker.Domain;

namespace NotificationsWorker.Infrastructure;

/// <summary>Delivers one notification. Throws when delivery fails.</summary>
public interface INotificationSender
{
    Task SendAsync(Notification notification, CancellationToken cancellationToken);
}

/// <summary>
/// Stand-in for an email/SMS provider. It logs instead of sending, takes a little time like a real
/// network call, and fails on purpose so the retry logic can be seen working:
/// randomly according to <see cref="NotificationOptions.SimulatedFailureRate"/>, and always for
/// recipients that contain "fail".
/// </summary>
public sealed class SimulatedNotificationSender : INotificationSender
{
    private readonly ILogger<SimulatedNotificationSender> _logger;
    private readonly NotificationOptions _options;

    public SimulatedNotificationSender(ILogger<SimulatedNotificationSender> logger, IOptions<NotificationOptions> options)
    {
        _logger = logger;
        _options = options.Value;
    }

    public async Task SendAsync(Notification notification, CancellationToken cancellationToken)
    {
        await Task.Delay(_options.SimulatedLatencyMs, cancellationToken);

        if (notification.Recipient.Contains("fail", StringComparison.OrdinalIgnoreCase)
            || Random.Shared.NextDouble() < _options.SimulatedFailureRate)
        {
            throw new InvalidOperationException($"{notification.Channel} provider rejected the message for {notification.Recipient}.");
        }

        _logger.LogInformation("{Channel} sent to {Recipient} (attempt {Attempt})", notification.Channel, notification.Recipient, notification.Attempts);
    }
}
