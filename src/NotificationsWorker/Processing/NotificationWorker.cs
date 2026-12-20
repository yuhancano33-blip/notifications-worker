using Microsoft.Extensions.Options;
using NotificationsWorker.Infrastructure;

namespace NotificationsWorker.Processing;

/// <summary>
/// Background service that drains the queue. Several notifications are processed in parallel
/// (Notifications:Concurrency), and an error in one never stops the worker.
/// </summary>
public sealed class NotificationWorker : BackgroundService
{
    private readonly INotificationQueue _queue;
    private readonly NotificationProcessor _processor;
    private readonly NotificationOptions _options;
    private readonly ILogger<NotificationWorker> _logger;

    public NotificationWorker(
        INotificationQueue queue,
        NotificationProcessor processor,
        IOptions<NotificationOptions> options,
        ILogger<NotificationWorker> logger)
    {
        _queue = queue;
        _processor = processor;
        _options = options.Value;
        _logger = logger;
    }

    protected override async Task ExecuteAsync(CancellationToken stoppingToken)
    {
        _logger.LogInformation("Notification worker started with concurrency {Concurrency}", _options.Concurrency);

        var parallel = new ParallelOptions
        {
            MaxDegreeOfParallelism = Math.Max(1, _options.Concurrency),
            CancellationToken = stoppingToken
        };

        try
        {
            await Parallel.ForEachAsync(_queue.ReadAllAsync(stoppingToken), parallel, async (id, ct) =>
            {
                try
                {
                    await _processor.ProcessAsync(id, ct);
                }
                catch (OperationCanceledException) when (ct.IsCancellationRequested)
                {
                    // shutting down
                }
                catch (Exception ex)
                {
                    _logger.LogError(ex, "Unexpected error processing notification {Id}", id);
                }
            });
        }
        catch (OperationCanceledException) when (stoppingToken.IsCancellationRequested)
        {
            // normal shutdown
        }

        _logger.LogInformation("Notification worker stopped");
    }
}
