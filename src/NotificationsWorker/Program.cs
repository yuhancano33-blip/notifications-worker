using System.Text.Json.Serialization;
using Microsoft.Extensions.Diagnostics.HealthChecks;
using NotificationsWorker;
using NotificationsWorker.Api;
using NotificationsWorker.Infrastructure;
using NotificationsWorker.Processing;

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<NotificationOptions>(builder.Configuration.GetSection(NotificationOptions.SectionName));

builder.Services.AddSingleton<INotificationQueue>(_ => new ChannelNotificationQueue(capacity: 1000));
builder.Services.AddSingleton<INotificationStore, InMemoryNotificationStore>();
builder.Services.AddSingleton<INotificationSender, SimulatedNotificationSender>();
builder.Services.AddSingleton<IRetryDelay, TaskRetryDelay>();
builder.Services.AddSingleton<NotificationProcessor>();
builder.Services.AddHostedService<NotificationWorker>();

builder.Services.ConfigureHttpJsonOptions(options =>
    options.SerializerOptions.Converters.Add(new JsonStringEnumConverter()));
builder.Services.AddProblemDetails();

// Unhealthy when the queue backs up: a sign the worker is stuck or the provider is down.
builder.Services.AddHealthChecks().AddCheck<QueueHealthCheck>("queue-depth");

var app = builder.Build();

app.UseExceptionHandler();
app.UseStatusCodePages();

app.MapGet("/", () => Results.Redirect("/api/stats"));
app.MapNotificationEndpoints();
app.MapHealthChecks("/health");

app.Run();

public sealed class QueueHealthCheck : IHealthCheck
{
    private readonly INotificationQueue _queue;

    public QueueHealthCheck(INotificationQueue queue)
    {
        _queue = queue;
    }

    public Task<HealthCheckResult> CheckHealthAsync(HealthCheckContext context, CancellationToken cancellationToken = default)
    {
        var depth = _queue.Count;
        return Task.FromResult(depth switch
        {
            < 500 => HealthCheckResult.Healthy($"{depth} waiting"),
            < 900 => HealthCheckResult.Degraded($"{depth} waiting"),
            _ => HealthCheckResult.Unhealthy($"{depth} waiting")
        });
    }
}

public partial class Program
{
}
