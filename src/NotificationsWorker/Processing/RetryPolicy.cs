namespace NotificationsWorker.Processing;

public interface IRetryDelay
{
    Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken);
}

public sealed class TaskRetryDelay : IRetryDelay
{
    public Task WaitAsync(TimeSpan delay, CancellationToken cancellationToken)
    {
        return delay <= TimeSpan.Zero ? Task.CompletedTask : Task.Delay(delay, cancellationToken);
    }
}

public static class RetryPolicy
{
    /// <summary>Exponential backoff: base, 2x base, 4x base... capped at 30 seconds.</summary>
    public static TimeSpan DelayBeforeRetry(int failedAttempt, int baseDelayMs)
    {
        var ms = baseDelayMs * Math.Pow(2, Math.Max(0, failedAttempt - 1));
        return TimeSpan.FromMilliseconds(Math.Min(ms, 30_000));
    }
}
