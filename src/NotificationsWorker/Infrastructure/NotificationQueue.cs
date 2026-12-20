using System.Threading.Channels;

namespace NotificationsWorker.Infrastructure;

public interface INotificationQueue
{
    ValueTask EnqueueAsync(Guid notificationId, CancellationToken cancellationToken = default);

    IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken);

    int Count { get; }
}

/// <summary>
/// In-process queue on top of System.Threading.Channels. Bounded, so a flood of requests
/// slows producers down instead of exhausting memory.
/// </summary>
public sealed class ChannelNotificationQueue : INotificationQueue
{
    private readonly Channel<Guid> _channel;

    public ChannelNotificationQueue(int capacity = 1000)
    {
        _channel = Channel.CreateBounded<Guid>(new BoundedChannelOptions(capacity)
        {
            FullMode = BoundedChannelFullMode.Wait,
            SingleWriter = false,
            SingleReader = false
        });
    }

    public int Count => _channel.Reader.Count;

    public ValueTask EnqueueAsync(Guid notificationId, CancellationToken cancellationToken = default)
    {
        return _channel.Writer.WriteAsync(notificationId, cancellationToken);
    }

    public IAsyncEnumerable<Guid> ReadAllAsync(CancellationToken cancellationToken)
    {
        return _channel.Reader.ReadAllAsync(cancellationToken);
    }
}
