# AdTracker API

[![.NET 10 CI](https://github.com/spy007/AdTrackerApi/actions/workflows/ci.yml/badge.svg?branch=main)](https://github.com/spy007/AdTrackerApi/actions/workflows/ci.yml)

A high-throughput .NET 10 / ASP.NET Core REST API for AdTech campaign management, asynchronous ad-event ingestion, budget enforcement, and real-time CTR analytics—backed by PostgreSQL 17, Docker Compose, GitHub Actions CI, and a structured AI Multi-Agent Workflow.

## Architecture Highlights & Tech Stack

- **Runtime & Web API:** .NET 10, ASP.NET Core Web API, OpenAPI at `/openapi/v1.json`.
- **Database & Containerization:** PostgreSQL 17 (`postgres:17-alpine` in Docker Compose), Entity Framework Core 10, Npgsql, and code-first migrations.
- **High-throughput Event Ingestion:** `POST /api/campaigns/events` decouples HTTP ingestion (`202 Accepted`) from database I/O with an unbounded `System.Threading.Channels` queue. A hosted `BackgroundService` uses `PeriodicTimer` to flush batches to PostgreSQL every three seconds.
- **Automated Budget Enforcement:** Event costs are evaluated during batch processing. If an event would exceed a campaign's budget, the campaign is paused (`IsActive = false`) and subsequent events for that campaign in the batch are discarded.
- **Real-Time CTR Analytics:** Aggregates persisted impressions, clicks, and spend, normalizes timestamps to UTC, and ranks active campaigns by CTR.
- **Automated Testing & CI:** xUnit, `WebApplicationFactory`, migration checks, and edge-case tests run through GitHub Actions.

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
| `POST` | `/api/campaigns/events` | — | `202 Accepted` when queued | `400 Bad Request` if the campaign is inactive or invalid; `404 Not Found` if the campaign does not exist |
| `GET` | `/api/campaigns/{id}/stats` | — | `200 OK` with campaign budget, spend, impressions, clicks, and CTR | `404 Not Found` if the campaign does not exist |
| `GET` | `/api/campaigns/top` | `limit` (optional integer; default `5`; valid range `1`–`50`) | `200 OK` with active campaigns ordered by descending CTR | `400 Bad Request` when `limit` is outside `1`–`50` or invalid |

- `POST /api/campaigns` accepts `name`, `budget`, and `isActive` (`isActive` defaults to `true`).
- `POST /api/campaigns/events` accepts `campaignId`, `eventType`, `cost`, and an optional `timestamp`. Timestamps with offsets are normalized to UTC; offset-free timestamps are treated as UTC.
- CTR is calculated as `(clicks / impressions) * 100`, rounded to two decimal places, and is `0` when impressions are zero. `GET /api/campaigns/top` uses campaign ID as a deterministic tie-breaker.

## Configuration

`AdTrackerApi/appsettings.json` defines the local Compose development connection:

```text
Host=localhost;Port=5432;Database=adtracker;Username=postgres;Password=postgres
```

Override this setting in other environments with `ConnectionStrings__DefaultConnection`.

The repository's `docker-compose.yml` uses PostgreSQL 17 with:

```yaml
services:
  postgres:
    image: postgres:17-alpine
    environment:
      POSTGRES_DB: adtracker
      POSTGRES_USER: postgres
      POSTGRES_PASSWORD: postgres
    ports:
      - "5432:5432"
    volumes:
      - postgres_data:/var/lib/postgresql/data
    healthcheck:
      test: ["CMD-SHELL", "pg_isready -U postgres -d adtracker"]
      interval: 5s
      timeout: 5s
      retries: 10

volumes:
  postgres_data:
```

Docker Compose exposes PostgreSQL on host port `5432` and persists data in the `postgres_data` named volume. In Development, the API listens at `http://localhost:5092` with the `http` launch profile and serves its OpenAPI schema at `/openapi/v1.json`.

## How to Run

Prerequisites: .NET 10 SDK and Docker Compose. Run all commands from the repository root.

1. Start PostgreSQL 17:

   ```bash
   docker compose up -d
   ```

   Wait until the PostgreSQL container reports healthy (`docker compose ps`).

2. Install the EF Core CLI if needed and apply migrations:

   ```bash
   dotnet tool install --global dotnet-ef --version 10.0.0
   dotnet ef database update --project AdTrackerApi/AdTrackerApi.csproj --startup-project AdTrackerApi/AdTrackerApi.csproj
   ```

   Skip the tool installation step if `dotnet-ef` is already installed.

3. Run the API:

   ```bash
   dotnet run --project AdTrackerApi/AdTrackerApi.csproj --launch-profile http
   ```

4. Run the xUnit test suite:

   ```bash
   dotnet test AdTracker.slnx --configuration Release
   ```
