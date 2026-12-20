namespace NotificationsWorker;

public sealed class NotificationOptions
{
    public const string SectionName = "Notifications";

    /// <summary>Total attempts per notification, including the first one.</summary>
    public int MaxAttempts { get; set; } = 4;

    /// <summary>Delay before the first retry. Each next retry waits twice as long.</summary>
    public int RetryBaseDelayMs { get; set; } = 500;

    /// <summary>How many notifications the worker sends at the same time.</summary>
    public int Concurrency { get; set; } = 4;

    /// <summary>Simulated provider: share of random failures (0 to 1).</summary>
    public double SimulatedFailureRate { get; set; } = 0.25;

    /// <summary>Simulated provider: time each send takes.</summary>
    public int SimulatedLatencyMs { get; set; } = 150;
}
