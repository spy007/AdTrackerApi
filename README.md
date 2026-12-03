[![.NET 10 CI](https://github.com/spy007/AdTrackerApi/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/spy007/AdTrackerApi/actions/workflows/ci.yml)

# AdTracker API

A .NET 10 / ASP.NET Core REST API for AdTech campaign management, asynchronous ad-event ingestion, budget enforcement, and CTR analytics. Production event delivery is backed by RabbitMQ and PostgreSQL 17; Docker Compose supplies the API, database, and broker.

## Architecture Highlights & Tech Stack

- **Runtime & Web API:** .NET 10, ASP.NET Core Web API, OpenAPI at `/openapi/v1.json` and Scalar interactive API documentation at `/scalar/v1`, both available only in Development.
- **Database:** PostgreSQL 17 (`postgres:17-alpine`), Entity Framework Core 10, Npgsql, and code-first migrations.
- **Event Broker:** RabbitMQ 4 management image, persistent JSON event messages, publisher confirms, and a hosted `BackgroundService` consumer.
- **Event Queueing:** `POST /api/campaigns/events` validates the campaign and publishes the event, returning `202 Accepted`. Production event processing uses RabbitMQ and a hosted `BackgroundService`, not `System.Threading.Channels`; the isolated in-memory `EventQueue` used by legacy/tests uses `ConcurrentQueue<AdEventDto>` plus `SemaphoreSlim` signaling and is not registered in production.
- **PostgreSQL Processing:** The RabbitMQ consumer loads one delivery at a time, persists events transactionally, acknowledges only after persistence, and uses the unique `EventId` index to ignore duplicate deliveries.
- **Budget Enforcement:** While processing, an event whose cost would exceed the remaining campaign budget pauses the campaign (`IsActive = false`) and does not persist the event. Missing or inactive campaigns are ignored by the worker.
- **CTR Analytics:** Aggregates persisted impressions, clicks, and spend and ranks active campaigns by CTR.
- **Docker Compose:** Starts PostgreSQL, RabbitMQ, and the API together with health-checked dependencies.
- **Automated Testing & CI:** xUnit and `WebApplicationFactory` run through GitHub Actions.

## Docker Compose Services

| Service | Image / exposure | Purpose |
| --- | --- | --- |
| `postgres` | `postgres:17-alpine`, host port `5432` | PostgreSQL database `adtracker`; credentials `postgres` / `postgres`; data is persisted in `postgres_data`. |
| `rabbitmq` | `rabbitmq:4-management-alpine`, AMQP `5672`, management UI `15672` | RabbitMQ broker and web management UI. |
| `api` | Built from the repository `Dockerfile`, host port `8080` | ASP.NET Core API listening on `http://+:8080`. |

RabbitMQ Compose defaults are `guest` / `guest`. Open the management UI at <http://localhost:15672>, using `guest` for both username and password. RabbitMQ is also exposed to AMQP clients on `localhost:5672`.

Compose waits for PostgreSQL and RabbitMQ health checks before starting the API. The Compose API sets `ASPNETCORE_ENVIRONMENT=Development`, so Scalar is available at <http://localhost:8080/scalar/v1> (and the OpenAPI document at `/openapi/v1.json`). Both documentation endpoints are mapped only in Development. On startup, the API automatically applies pending EF Core migrations to relational databases; InMemory providers are skipped. The `AddAdEventStableId` migration backfills existing `AdEvents` rows with `gen_random_uuid()` values before making `EventId` non-null and adding its unique index. Newly submitted events get an `EventId` from the API DTO default; at persistence, the unique index prevents duplicate rows and the worker treats an already-persisted `EventId` as a duplicate. The named `postgres_data` volume preserves database state across container recreation.

## RabbitMQ Event Flow and Reliability

1. `POST /api/campaigns/events` validates `EventId`, `CampaignId`, `EventType`, `Cost`, and `Timestamp`, then verifies that the campaign exists and is active.
2. `RabbitMqEventPublisher` serializes the event as JSON and publishes it persistently with an application/content type to the default exchange with routing key `ad-events`.
3. `RabbitMqTopology` declares the durable `ad-events` queue, its durable retry exchange, and a durable dead-letter queue. The main queue routes expired or rejected deliveries to `ad-events.dead`.
4. The `EventProcessorWorker` consumes one delivery at a time. It persists to PostgreSQL first, then sends a RabbitMQ acknowledgement. Duplicate `EventId` values are ignored under the database's unique index.
5. Malformed or invalid payloads are dead-lettered rather than retried.
6. Transient PostgreSQL/Npgsql failures are moved through retry delay queues. With the default `RetryDelaySeconds: 5`, the three queues use approximately 5, 30, and 120 seconds of TTL. Routing for retry numbers beyond the three declared stages continues to use the longest retry stage.
7. `MaxRetryAttempts: 5` is tracked in the `x-retry-count` message header. When a delivery reaches the limit, it is negatively acknowledged to the `ad-events.dead` dead-letter queue. A permanent persistence failure is also dead-lettered.
8. If a retry publish fails, the consumer requeues the original delivery. On worker shutdown, an in-progress delivery remains unacknowledged for RabbitMQ redelivery.

The topology names are:

- Main queue: `ad-events`
- Retry exchange: `ad-events.retry`
- Retry routes/queues: `retry.1`, `retry.2`, `retry.3`
- Dead-letter exchange and queue: `ad-events.dead`

## AI Multi-Agent Engineering Workflow

This repository uses specialized Copilot subagents defined in [`.github/agents/`](.github/agents/) to automate and enforce quality across the software development lifecycle:

- **`dotnet-orchestrator`** — coordinates the full feature pipeline in order: Implement → Review → Fix → Test → Document. It delegates each phase to isolated subagents and never edits application, test, or documentation files directly.
- **`dotnet-coder`** — implements .NET 10 endpoints, DTOs, EF Core services, and production-ready fixes, and verifies `dotnet build AdTracker.slnx`; it does not write tests.
- **`dotnet-reviewer`** — audits `git diff` without editing code, checking `CancellationToken` propagation, null safety, concurrency edge cases, HTTP status codes, and OpenAPI/Swagger metadata; it reports blockers and improvements.
- **`dotnet-tester`** — writes and updates xUnit and `WebApplicationFactory` integration tests, including happy paths, validation/error paths, budget exhaustion, timestamp normalization, and pagination edge cases, then runs `dotnet test AdTracker.slnx`.
- **`dotnet-docs`** — maintains `README.md` and technical documentation strictly from verified controllers, models, infrastructure, agents, and repository diffs.

## API Endpoints

All routes are served by `CampaignsController` under `/api/campaigns`. Request and response bodies use camelCase JSON.

| Method | Route | Query parameters | Success | Other implemented responses |
| --- | --- | --- | --- | --- |
| `POST` | `/api/campaigns` | — | `200 OK` with the created campaign | `400 Bad Request` for invalid model binding |
| `POST` | `/api/campaigns/events` | — | `202 Accepted` with `{ status: "Queued for processing" }` | `400 Bad Request` for invalid event fields or an inactive campaign; `404 Not Found` if the campaign does not exist |
| `GET` | `/api/campaigns/{id}/stats` | — | `200 OK` with campaign budget, spend, impressions, clicks, and CTR | `404 Not Found` if the campaign does not exist |
| `GET` | `/api/campaigns/top` | `limit` (optional integer; default `5`; valid range `1`–`50`) | `200 OK` with active campaigns ordered by descending CTR | `400 Bad Request` when `limit` is outside `1`–`50` or invalid |

- `POST /api/campaigns` accepts `name`, `budget`, and `isActive` (`isActive` defaults to `true`).
- `POST /api/campaigns/events` accepts `eventId` (GUID; defaults to a new GUID), `campaignId`, `eventType`, `cost`, and `timestamp` (defaults to the current UTC time). Event type is case-insensitive for validation and is restricted to `Impression` or `Click`; cost cannot be negative. Timestamps with offsets are normalized to UTC; offset-free timestamps are treated as UTC. `EventId` cannot be the empty GUID.
- CTR is calculated as `(clicks / impressions) * 100`, rounded to two decimal places, and is `0` when impressions are zero. `GET /api/campaigns/top` ranks campaigns using the unrounded CTR ratio, so two close ratios can rank differently even if their displayed percentages are equal; campaign ID is used as the deterministic tie-breaker for exact ratio ties.

## Configuration

`AdTrackerApi/appsettings.json` defines local development defaults:

```text
PostgreSQL: Host=localhost;Port=5432;Database=adtracker;Username=postgres;Password=postgres
RabbitMQ:   HostName=localhost;Port=5672;Username=guest;Password=guest
```

Configure PostgreSQL with `ConnectionStrings__DefaultConnection`. The Compose API uses:

```text
Host=postgres;Port=5432;Database=adtracker;Username=postgres;Password=postgres
RabbitMQ__HostName=rabbitmq
```

RabbitMQ settings can be overridden individually under the `RabbitMQ` configuration section, including `HostName`, `Port`, `UserName`, `Password`, `QueueName`, `RetryDelaySeconds`, and `MaxRetryAttempts`. `RabbitMQ:UseInMemoryPublisher=true` selects the in-memory test publisher instead of RabbitMQ; the Testing environment also selects that publisher automatically and does not start the RabbitMQ hosted consumer.

The API service listens on host port `8080`. A local `dotnet run` using the `http` launch profile listens on `http://localhost:5092`, as defined by its launch profile.

## How to Run

Prerequisites: .NET 10 SDK and Docker Compose. Run all commands from the repository root. Docker Compose builds and starts the API on `http://localhost:8080`.

1. Start PostgreSQL 17, RabbitMQ, and the API:

   ```bash
   docker compose up -d
   ```

   Inspect service readiness with `docker compose ps`. RabbitMQ Management is available at <http://localhost:15672> (`guest` / `guest`).

2. The Compose API applies pending migrations automatically at startup. To run the API locally instead, stop the Compose API and apply migrations explicitly (the command is safe when Compose has already applied them):

   ```bash
   docker compose stop api
   dotnet ef database update --project AdTrackerApi/AdTrackerApi.csproj --startup-project AdTrackerApi/AdTrackerApi.csproj
   dotnet run --project AdTrackerApi/AdTrackerApi.csproj --launch-profile http
   ```

   Install the EF Core CLI (`dotnet-ef` 10) if it is not already available.

3. Run the xUnit test suite:

   ```bash
   dotnet test AdTracker.slnx --configuration Release
   ```
