# Notifications Worker

![CI](https://github.com/yuhancano33-blip/notifications-worker/actions/workflows/ci.yml/badge.svg)

A notification service in **.NET 8**: an API accepts email and SMS requests instantly, and a **background worker** delivers them from an in-process queue, retrying failures with **exponential backoff**.

I built it to show the patterns behind most "send it later" features (emails, webhooks, report generation): fast responses with `202 Accepted`, a bounded queue, parallel processing, retries and observability.

## How it works

```
POST /api/notifications ──► validate ──► store (Queued) ──► Channel<Guid> queue ──► 202 Accepted
                                                                  │
                                              NotificationWorker (BackgroundService)
                                              Parallel.ForEachAsync, N at a time
                                                                  │
                                       NotificationProcessor ──► INotificationSender
                                       retry: 500 ms, 1 s, 2 s… (max attempts) ──► Sent / Failed
```

- **System.Threading.Channels**: bounded queue, so a burst of requests slows producers down instead of exhausting memory.
- **BackgroundService + Parallel.ForEachAsync**: processes several notifications at once (`Notifications:Concurrency`); an error in one never stops the worker.
- **Retry policy**: exponential backoff capped at 30 s; after `MaxAttempts` the notification is marked `Failed` with the last error.
- **Thread safety**: the worker updates a notification while the API reads it, so state changes go through a lock and the API returns consistent snapshots.
- **Simulated provider**: instead of a real email/SMS service it logs, adds latency and fails randomly (`SimulatedFailureRate`) or always for recipients containing `fail`, so retries are visible. Replacing it only requires another `INotificationSender`.
- **Health check**: `/health` reports Degraded or Unhealthy when the queue backs up.

## Endpoints

| Method | Route | Description |
|---|---|---|
| POST | `/api/notifications` | Queue an email or SMS; returns `202` with a `Location` header |
| GET | `/api/notifications/{id}` | Status: Queued, Sending, Sent or Failed, with attempts and last error |
| GET | `/api/notifications?status=Failed&take=50` | Latest notifications, optionally by status |
| GET | `/api/stats` | Queue depth and counts by status |
| GET | `/health` | Health including queue depth |

Validation: emails must look like an email, SMS recipients need 7 to 15 digits, SMS text is limited to 160 characters.

## Run it

```bash
dotnet run --project src/NotificationsWorker
# or
docker build -t notifications-worker . && docker run -p 8080:8080 notifications-worker
```

Then send the requests in [`requests.http`](requests.http) (VS Code REST Client or Visual Studio), or:

```bash
curl -X POST http://localhost:5276/api/notifications \
  -H "Content-Type: application/json" \
  -d '{"channel":"Email","recipient":"fail@example.com","message":"Watch the retries"}'
```

Settings live in `appsettings.json` under `Notifications` (max attempts, base delay, concurrency, simulated failure rate and latency).

## Tests

```bash
dotnet test
```

- Unit tests: retries and backoff timing (with a fake delay, so they run instantly), giving up after max attempts, queue order and validation rules.
- Integration tests with `WebApplicationFactory`: the real API and background worker run together; tests post notifications and wait for the worker to send them, including 25 at once.

CI builds, runs all tests and builds the Docker image on every push.

## Author

**Yorlan Marroquín Cano** · .NET Full Stack Developer · Medellín, Colombia
[Portfolio](https://yuhancano33-blip.github.io) · [LinkedIn](https://www.linkedin.com/in/yorlan-cano) · [GitHub](https://github.com/yuhancano33-blip)
