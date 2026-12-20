using System.Collections.Concurrent;
using NotificationsWorker.Domain;

namespace NotificationsWorker.Infrastructure;

public interface INotificationStore
{
    void Add(Notification notification);

    Notification? Get(Guid id);

    IReadOnlyList<Notification> List(NotificationStatus? status, int take);
}

/// <summary>Thread-safe in-memory store. Swapping it for a database only means another implementation.</summary>
public sealed class InMemoryNotificationStore : INotificationStore
{
    private readonly ConcurrentDictionary<Guid, Notification> _items = new();

    public void Add(Notification notification)
    {
        _items[notification.Id] = notification;
    }

    public Notification? Get(Guid id)
    {
        return _items.TryGetValue(id, out var notification) ? notification : null;
    }

    public IReadOnlyList<Notification> List(NotificationStatus? status, int take)
    {
        return _items.Values
            .Where(n => status is null || n.Status == status)
            .OrderByDescending(n => n.CreatedAt)
            .Take(take)
            .ToList();
    }
}
