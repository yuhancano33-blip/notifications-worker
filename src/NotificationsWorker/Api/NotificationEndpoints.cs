using System.Text.RegularExpressions;
using NotificationsWorker.Domain;
using NotificationsWorker.Infrastructure;

namespace NotificationsWorker.Api;

public sealed record SendNotificationRequest(NotificationChannel? Channel, string? Recipient, string? Subject, string? Message);

public static partial class NotificationEndpoints
{
    public static IEndpointRouteBuilder MapNotificationEndpoints(this IEndpointRouteBuilder app)
    {
        var group = app.MapGroup("/api/notifications");

        // Accepts the request immediately; the worker delivers it in the background.
        group.MapPost("/", async (SendNotificationRequest request, INotificationStore store, INotificationQueue queue, CancellationToken ct) =>
        {
            var errors = Validate(request);
            if (errors.Count > 0)
            {
                return Results.ValidationProblem(errors);
            }

            var notification = new Notification(
                request.Channel!.Value,
                request.Recipient!.Trim(),
                string.IsNullOrWhiteSpace(request.Subject) ? null : request.Subject.Trim(),
                request.Message!.Trim());

            store.Add(notification);
            await queue.EnqueueAsync(notification.Id, ct);

            return Results.Accepted($"/api/notifications/{notification.Id}", notification.Snapshot());
        });

        group.MapGet("/{id:guid}", (Guid id, INotificationStore store) =>
            store.Get(id) is { } notification ? Results.Ok(notification.Snapshot()) : Results.NotFound());

        group.MapGet("/", (NotificationStatus? status, int? take, INotificationStore store) =>
            Results.Ok(store.List(status, Math.Clamp(take ?? 50, 1, 200)).Select(n => n.Snapshot())));

        app.MapGet("/api/stats", (INotificationStore store, INotificationQueue queue) =>
        {
            var all = store.List(null, int.MaxValue);
            return Results.Ok(new
            {
                waitingInQueue = queue.Count,
                total = all.Count,
                byStatus = Enum.GetValues<NotificationStatus>().ToDictionary(s => s.ToString(), s => all.Count(n => n.Status == s))
            });
        });

        return app;
    }

    internal static Dictionary<string, string[]> Validate(SendNotificationRequest request)
    {
        var errors = new Dictionary<string, string[]>();

        if (request.Channel is null)
        {
            errors["channel"] = new[] { "Channel is required: Email or Sms." };
        }

        if (string.IsNullOrWhiteSpace(request.Recipient))
        {
            errors["recipient"] = new[] { "Recipient is required." };
        }
        else if (request.Channel == NotificationChannel.Email && !EmailPattern().IsMatch(request.Recipient.Trim()))
        {
            errors["recipient"] = new[] { "Recipient must be a valid email address." };
        }
        else if (request.Channel == NotificationChannel.Sms && !PhonePattern().IsMatch(request.Recipient.Trim()))
        {
            errors["recipient"] = new[] { "Recipient must be a phone number with 7 to 15 digits, optionally starting with +." };
        }

        if (string.IsNullOrWhiteSpace(request.Message))
        {
            errors["message"] = new[] { "Message is required." };
        }
        else if (request.Channel == NotificationChannel.Sms && request.Message.Length > 160)
        {
            errors["message"] = new[] { "SMS messages can have at most 160 characters." };
        }
        else if (request.Message.Length > 5000)
        {
            errors["message"] = new[] { "Message can have at most 5000 characters." };
        }

        return errors;
    }

    [GeneratedRegex(@"^[^@\s]+@[^@\s]+\.[^@\s]+$")]
    private static partial Regex EmailPattern();

    [GeneratedRegex(@"^\+?\d{7,15}$")]
    private static partial Regex PhonePattern();
}
