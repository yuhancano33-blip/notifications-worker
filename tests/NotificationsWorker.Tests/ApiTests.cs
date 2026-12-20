using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.Json.Serialization;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Mvc.Testing;
using NotificationsWorker.Domain;

namespace NotificationsWorker.Tests;

/// <summary>Runs the real API and background worker, with the simulated provider made deterministic and fast.</summary>
public class WorkerFactory : WebApplicationFactory<Program>
{
    protected override void ConfigureWebHost(IWebHostBuilder builder)
    {
        builder.UseSetting("Notifications:SimulatedFailureRate", "0");
        builder.UseSetting("Notifications:SimulatedLatencyMs", "0");
        builder.UseSetting("Notifications:RetryBaseDelayMs", "0");
        builder.UseSetting("Notifications:MaxAttempts", "3");
    }
}

public class ApiTests : IClassFixture<WorkerFactory>
{
    private static readonly JsonSerializerOptions Json = new(JsonSerializerDefaults.Web)
    {
        Converters = { new JsonStringEnumConverter() }
    };

    private readonly HttpClient _client;

    public ApiTests(WorkerFactory factory)
    {
        _client = factory.CreateClient();
    }

    private async Task<NotificationSnapshot> SendAsync(object body)
    {
        var response = await _client.PostAsJsonAsync("/api/notifications", body);
        Assert.Equal(HttpStatusCode.Accepted, response.StatusCode);
        Assert.NotNull(response.Headers.Location);
        return (await response.Content.ReadFromJsonAsync<NotificationSnapshot>(Json))!;
    }

    private async Task<NotificationSnapshot> WaitUntilFinishedAsync(Guid id)
    {
        for (var i = 0; i < 100; i++)
        {
            var current = await _client.GetFromJsonAsync<NotificationSnapshot>($"/api/notifications/{id}", Json);
            if (current!.Status is NotificationStatus.Sent or NotificationStatus.Failed)
            {
                return current;
            }

            await Task.Delay(50);
        }

        throw new TimeoutException("The worker did not finish the notification in time.");
    }

    [Fact]
    public async Task Post_IsAccepted_AndWorkerSendsIt()
    {
        var accepted = await SendAsync(new { channel = "Email", recipient = "ana@test.com", subject = "Hi", message = "Your order shipped" });

        var finished = await WaitUntilFinishedAsync(accepted.Id);

        Assert.Equal(NotificationStatus.Sent, finished.Status);
        Assert.Equal(1, finished.Attempts);
    }

    [Fact]
    public async Task RejectedRecipient_FailsAfterMaxAttempts()
    {
        var accepted = await SendAsync(new { channel = "Email", recipient = "fail@test.com", message = "Will not arrive" });

        var finished = await WaitUntilFinishedAsync(accepted.Id);

        Assert.Equal(NotificationStatus.Failed, finished.Status);
        Assert.Equal(3, finished.Attempts);
        Assert.Contains("rejected", finished.LastError);
    }

    [Fact]
    public async Task InvalidRequest_ReturnsValidationProblem()
    {
        var response = await _client.PostAsJsonAsync("/api/notifications", new { channel = "Sms", recipient = "abc", message = "" });

        Assert.Equal(HttpStatusCode.BadRequest, response.StatusCode);
        var body = await response.Content.ReadAsStringAsync();
        Assert.Contains("recipient", body);
        Assert.Contains("message", body);
    }

    [Fact]
    public async Task UnknownNotification_ReturnsNotFound()
    {
        var response = await _client.GetAsync($"/api/notifications/{Guid.NewGuid()}");

        Assert.Equal(HttpStatusCode.NotFound, response.StatusCode);
    }

    [Fact]
    public async Task ManyNotifications_AreAllProcessed()
    {
        var ids = new List<Guid>();
        for (var i = 0; i < 25; i++)
        {
            ids.Add((await SendAsync(new { channel = "Sms", recipient = $"30012345{i:00}", message = $"Code {i}" })).Id);
        }

        foreach (var id in ids)
        {
            Assert.Equal(NotificationStatus.Sent, (await WaitUntilFinishedAsync(id)).Status);
        }
    }

    [Fact]
    public async Task Health_IsHealthy()
    {
        Assert.Equal("Healthy", await _client.GetStringAsync("/health"));
    }
}
