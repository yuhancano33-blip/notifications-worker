namespace NotificationsWorker.Domain;

public enum NotificationChannel
{
    Email,
    Sms
}

public enum NotificationStatus
{
    Queued,
    Sending,
    Sent,
    Failed
}

/// <summary>
/// A message waiting to be delivered. The API creates it, the background worker updates its status.
/// Status changes go through a lock because the API reads while the worker writes.
/// </summary>
public sealed class Notification
{
    private readonly object _sync = new();

    public Notification(NotificationChannel channel, string recipient, string? subject, string message)
    {
        Channel = channel;
        Recipient = recipient;
        Subject = subject;
        Message = message;
    }

    public Guid Id { get; } = Guid.NewGuid();
    public NotificationChannel Channel { get; }
    public string Recipient { get; }
    public string? Subject { get; }
    public string Message { get; }
    public DateTimeOffset CreatedAt { get; } = DateTimeOffset.UtcNow;

    public NotificationStatus Status { get; private set; } = NotificationStatus.Queued;
    public int Attempts { get; private set; }
    public string? LastError { get; private set; }
    public DateTimeOffset? SentAt { get; private set; }

    public void StartAttempt()
    {
        lock (_sync)
        {
            Status = NotificationStatus.Sending;
            Attempts++;
        }
    }

    public void MarkSent(DateTimeOffset when)
    {
        lock (_sync)
        {
            Status = NotificationStatus.Sent;
            SentAt = when;
            LastError = null;
        }
    }

    /// <summary>Records a failed attempt. The notification only becomes Failed when no retries are left.</summary>
    public void RecordFailure(string error, bool giveUp)
    {
        lock (_sync)
        {
            LastError = error;
            Status = giveUp ? NotificationStatus.Failed : NotificationStatus.Queued;
        }
    }

    /// <summary>Consistent copy for API responses.</summary>
    public NotificationSnapshot Snapshot()
    {
        lock (_sync)
        {
            return new NotificationSnapshot(Id, Channel, Recipient, Subject, Status, Attempts, LastError, CreatedAt, SentAt);
        }
    }
}

public sealed record NotificationSnapshot(
    Guid Id,
    NotificationChannel Channel,
    string Recipient,
    string? Subject,
    NotificationStatus Status,
    int Attempts,
    string? LastError,
    DateTimeOffset CreatedAt,
    DateTimeOffset? SentAt);
