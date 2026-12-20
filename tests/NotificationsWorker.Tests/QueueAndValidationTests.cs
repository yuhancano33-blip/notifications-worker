using NotificationsWorker.Api;
using NotificationsWorker.Domain;
using NotificationsWorker.Infrastructure;

namespace NotificationsWorker.Tests;

public class QueueAndValidationTests
{
    [Fact]
    public async Task Queue_DeliversItemsInOrder()
    {
        var queue = new ChannelNotificationQueue(capacity: 10);
        var ids = new[] { Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid() };
        foreach (var id in ids)
        {
            await queue.EnqueueAsync(id);
        }

        Assert.Equal(3, queue.Count);

        using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(2));
        var read = new List<Guid>();
        await foreach (var id in queue.ReadAllAsync(cts.Token))
        {
            read.Add(id);
            if (read.Count == ids.Length)
            {
                break;
            }
        }

        Assert.Equal(ids, read);
    }

    [Theory]
    [InlineData(NotificationChannel.Email, "ana@test.com", "Hello", true)]
    [InlineData(NotificationChannel.Email, "not-an-email", "Hello", false)]
    [InlineData(NotificationChannel.Sms, "+573001234567", "Code 1234", true)]
    [InlineData(NotificationChannel.Sms, "12ab", "Code", false)]
    [InlineData(NotificationChannel.Email, "ana@test.com", "", false)]
    public void Validate_ChecksRecipientByChannel(NotificationChannel channel, string recipient, string message, bool valid)
    {
        var errors = NotificationEndpoints.Validate(new SendNotificationRequest(channel, recipient, null, message));

        Assert.Equal(valid, errors.Count == 0);
    }

    [Fact]
    public void Validate_LimitsSmsTo160Characters()
    {
        var errors = NotificationEndpoints.Validate(new SendNotificationRequest(NotificationChannel.Sms, "3001234567", null, new string('x', 161)));

        Assert.True(errors.ContainsKey("message"));
    }

    [Fact]
    public void Validate_RequiresChannel()
    {
        var errors = NotificationEndpoints.Validate(new SendNotificationRequest(null, "ana@test.com", null, "Hi"));

        Assert.True(errors.ContainsKey("channel"));
    }
}
