using Microsoft.Extensions.Logging.Abstractions;
using Microsoft.Extensions.Options;
using NotificationsWorker.Domain;
using NotificationsWorker.Infrastructure;
using NotificationsWorker.Processing;

namespace NotificationsWorker.Tests;

public class NotificationProcessorTests
{
    /// <summary>Fails a set number of times, then succeeds.</summary>
    private sealed class ScriptedSender : INotificationSender
    {
        private int _failuresLeft;

        public ScriptedSender(int failures)
        {
            _failuresLeft = failures;
        }

        public int Calls { get; private set; }

        public Task SendAsync(Notification notification, CancellationToken cancellationToken)
        {
            Calls++;
            if (_failuresLeft-- > 0)
            {
                throw new InvalidOperationException($"provider down ({Calls})");
            }

            return Task.CompletedTask;
        }
    }

    /// <summary>Records the waits instead of sleeping, so tests run instantly.</summary>
    private sealed class RecordingDelay : IRetryDelay
    {
        public List<TimeSpan> Waits { get; } = new();

        public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
        {
            Waits.Add(delay);
            return Task.CompletedTask;
        }
    }

    private static (NotificationProcessor Processor, Notification Notification, RecordingDelay Delay) Create(int failures, int maxAttempts = 4, ScriptedSender? sender = null)
    {
        var store = new InMemoryNotificationStore();
        var notification = new Notification(NotificationChannel.Email, "ana@test.com", "Hi", "Hello");
        store.Add(notification);
        var delay = new RecordingDelay();
        var options = Options.Create(new NotificationOptions { MaxAttempts = maxAttempts, RetryBaseDelayMs = 100 });
        var processor = new NotificationProcessor(store, sender ?? new ScriptedSender(failures), delay, options, NullLogger<NotificationProcessor>.Instance);
        return (processor, notification, delay);
    }

    [Fact]
    public async Task SendsOnFirstAttempt()
    {
        var (processor, notification, delay) = Create(failures: 0);

        await processor.ProcessAsync(notification.Id, CancellationToken.None);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(1, notification.Attempts);
        Assert.NotNull(notification.SentAt);
        Assert.Empty(delay.Waits);
    }

    [Fact]
    public async Task RetriesWithExponentialBackoff_ThenSucceeds()
    {
        var (processor, notification, delay) = Create(failures: 2);

        await processor.ProcessAsync(notification.Id, CancellationToken.None);

        Assert.Equal(NotificationStatus.Sent, notification.Status);
        Assert.Equal(3, notification.Attempts);
        Assert.Null(notification.LastError);
        Assert.Equal(new[] { TimeSpan.FromMilliseconds(100), TimeSpan.FromMilliseconds(200) }, delay.Waits);
    }

    [Fact]
    public async Task GivesUpAfterMaxAttempts()
    {
        var sender = new ScriptedSender(failures: 10);
        var (processor, notification, delay) = Create(failures: 10, maxAttempts: 3, sender: sender);

        await processor.ProcessAsync(notification.Id, CancellationToken.None);

        Assert.Equal(NotificationStatus.Failed, notification.Status);
        Assert.Equal(3, notification.Attempts);
        Assert.Equal(3, sender.Calls);
        Assert.Equal("provider down (3)", notification.LastError);
        Assert.Equal(2, delay.Waits.Count);
    }

    [Fact]
    public async Task UnknownId_IsIgnored()
    {
        var (processor, _, _) = Create(failures: 0);

        await processor.ProcessAsync(Guid.NewGuid(), CancellationToken.None);
    }

    [Theory]
    [InlineData(1, 500)]
    [InlineData(2, 1000)]
    [InlineData(3, 2000)]
    [InlineData(20, 30000)]
    public void BackoffDoublesAndIsCapped(int failedAttempt, int expectedMs)
    {
        Assert.Equal(TimeSpan.FromMilliseconds(expectedMs), RetryPolicy.DelayBeforeRetry(failedAttempt, 500));
    }
}
