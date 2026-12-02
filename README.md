# AdTracker API

An ASP.NET Core API for campaign management, queued ad-event ingestion, and campaign analytics.

## Key Features & Tech Stack

- **Runtime:** .NET 10 / ASP.NET Core Web API.
- **Persistence:** PostgreSQL 17 (`postgres:17-alpine` in Docker Compose), EF Core 10, and Npgsql. The initial migration creates `Campaigns` and `AdEvents`.
- **Event processing:** `POST /api/campaigns/events` enqueues events in an unbounded `System.Threading.Channels` channel. A hosted `BackgroundService` drains the queue and saves batches every three seconds.
- **Budget enforcement:** Event costs are checked during batch processing. If the next event would exceed a campaign's budget, the campaign is paused and that event and later events in that campaign's batch are not saved.
- **Analytics:** Campaign stats report persisted events; queued events may not appear until a worker flush. The top-campaign endpoint ranks active campaigns by CTR.
- **Testing:** xUnit tests cover timestamp normalization, campaign stats, top-campaign API behavior, and PostgreSQL migration generation.

## API Endpoints

All routes are served by the `CampaignsController` under `/api/campaigns`. Request bodies use JSON.

| Method | Route | Query parameters | Success | Other implemented responses |
| --- | --- | --- | --- | --- |
| `POST` | `/api/campaigns` | — | `200 OK` with the created campaign | `400 Bad Request` for invalid model binding |
| `POST` | `/api/campaigns/events` | — | `202 Accepted` when queued | `400 Bad Request` if the campaign is inactive; `404 Not Found` if it does not exist; `400 Bad Request` for invalid model binding |
| `GET` | `/api/campaigns/{id}/stats` | — | `200 OK` with campaign budget, persisted spend, impression/click counts, and CTR | `404 Not Found` if the campaign does not exist |
| `GET` | `/api/campaigns/top` | `limit` (optional integer; defaults to `5`; valid range `1`–`50`) | `200 OK` with active campaigns ordered by descending CTR | `400 Bad Request` when `limit` is outside `1`–`50` or cannot be bound |

`POST /api/campaigns` accepts the `Campaign` fields `name`, `budget`, and `isActive` (which defaults to `true` in the model). `POST /api/campaigns/events` accepts `campaignId`, `eventType`, `cost`, and an optional `timestamp`; timestamps with offsets are normalized to UTC, and offset-free timestamps are interpreted as UTC. The controller does not restrict `eventType` to a fixed set.

The stats endpoint calculates against events already stored in PostgreSQL. CTR is clicks divided by impressions, expressed as a percentage and rounded to two decimal places; when there are no impressions it is zero. The top endpoint includes active campaigns without impressions with a zero CTR, and uses campaign ID as a tie-breaker.

## Configuration

`AdTrackerApi/appsettings.json` defines `ConnectionStrings:DefaultConnection` as:

```text
Host=localhost;Port=5432;Database=adtracker;Username=postgres;Password=postgres
```

These are local Compose development credentials. Override the setting for another environment with `ConnectionStrings__DefaultConnection` (or the corresponding ASP.NET Core configuration provider). Compose publishes PostgreSQL on host port `5432` and persists its data in the `postgres_data` named volume.

In Development, the API maps its generated OpenAPI document at `/openapi/v1.json`. The `http` launch profile listens at `http://localhost:5092`.

## How to Run

Prerequisites: the .NET 10 SDK and Docker Compose. Run commands from the repository root.

1. Start PostgreSQL:

   ```bash
   docker compose up -d
   ```

   Wait until the `postgres` service reports `healthy` (`docker compose ps`); its health check uses `pg_isready`.

2. Install the EF Core CLI if it is not already available, then apply migrations:

   ```bash
   dotnet tool install --global dotnet-ef --version 10.0.0
   dotnet ef database update --project AdTrackerApi/AdTrackerApi.csproj --startup-project AdTrackerApi/AdTrackerApi.csproj
   ```

   Skip the install command when `dotnet-ef` is already installed.

3. Start the API (in its own terminal):

   ```bash
   dotnet run --project AdTrackerApi/AdTrackerApi.csproj --launch-profile http
   ```

4. Run the test suite:

   ```bash
   dotnet test AdTracker.slnx
   ```

## AI Multi-Agent Workflow

Agent definitions are in [`.github/agents/`](.github/agents/):

- **`dotnet-orchestrator`** — coordinates implementation, review, blocker fixes, tests, and documentation in that order; delegates rather than editing files itself.
- **`dotnet-coder`** — implements .NET API features and builds `AdTracker.slnx`; does not write tests.
- **`dotnet-reviewer`** — reviews diffs for cancellation handling, null safety, edge cases, status codes, and OpenAPI metadata; reports blockers and improvements without editing.
- **`dotnet-tester`** — creates and runs xUnit unit and `WebApplicationFactory` integration tests.
- **`dotnet-docs`** — keeps this README and technical documentation aligned with verified repository implementation.
