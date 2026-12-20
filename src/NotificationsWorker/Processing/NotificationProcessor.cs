using Microsoft.Extensions.Options;
using NotificationsWorker.Domain;
using NotificationsWorker.Infrastructure;

namespace NotificationsWorker.Processing;

/// <summary>Delivers one notification, retrying with exponential backoff until it is sent or out of attempts.</summary>
public sealed class NotificationProcessor
{
    private readonly INotificationStore _store;
    private readonly INotificationSender _sender;
    private readonly IRetryDelay _delay;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationProcessor> _logger;

    public NotificationProcessor(
        INotificationStore store,
        INotificationSender sender,
        IRetryDelay delay,
        IOptions<NotificationOptions> options,
        ILogger<NotificationProcessor> logger)
    {
        _store = store;
        _sender = sender;
        _delay = delay;
        _options = options.Value;
        _logger = logger;
    }

    public async Task ProcessAsync(Guid notificationId, CancellationToken cancellationToken)
    {
        var notification = _store.Get(notificationId);
        if (notification is null)
        {
            _logger.LogWarning("Notification {Id} was queued but not found", notificationId);
            return;
        }

        var maxAttempts = Math.Max(1, _options.MaxAttempts);

        while (true)
        {
            notification.StartAttempt();
            try
            {
                await _sender.SendAsync(notification, cancellationToken);
                notification.MarkSent(DateTimeOffset.UtcNow);
                return;
            }
            catch (OperationCanceledException) when (cancellationToken.IsCancellationRequested)
            {
                notification.RecordFailure("Stopped before delivery (service shutting down).", giveUp: false);
                throw;
            }
            catch (Exception ex)
            {
                var giveUp = notification.Attempts >= maxAttempts;
                notification.RecordFailure(ex.Message, giveUp);

                if (giveUp)
                {
                    _logger.LogError("Notification {Id} failed after {Attempts} attempts: {Error}", notification.Id, notification.Attempts, ex.Message);
                    return;
                }

                var wait = RetryPolicy.DelayBeforeRetry(notification.Attempts, _options.RetryBaseDelayMs);
                _logger.LogWarning("Notification {Id} attempt {Attempt} failed, retrying in {Delay} ms", notification.Id, notification.Attempts, wait.TotalMilliseconds);
                await _delay.WaitAsync(wait, cancellationToken);
            }
        }
    }
}
