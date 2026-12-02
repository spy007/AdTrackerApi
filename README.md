# AdTracker API (AdTech Event Ingestion & Analytics)

A high-throughput REST API built with **.NET** and **ASP.NET Core** for tracking ad impressions, clicks, campaign budgets, and real-time CTR metrics. Inspired by real-world AdTech data pipelines.

## Key Features
* **Asynchronous Event Ingestion (Producer-Consumer):** Uses `System.Threading.Channels` (`Channel<T>`) to accept ad events with `202 Accepted` without blocking on database I/O.
* **Background Batch Processing:** A `BackgroundService` worker (`PeriodicTimer`) flushes queued events to PostgreSQL in batches every 3 seconds.
* **Automated Budget Enforcement:** Tracks campaign spend in real time and automatically pauses campaigns (`IsActive = false`) once the budget cap is reached.
* **Real-Time Analytics:** Aggregates impressions, clicks, remaining budget, and calculates **CTR (Click-Through Rate)** via Entity Framework Core.
* **Unit Tested:** Covered with **xUnit** tests using EF Core In-Memory database provider.

## Tech Stack
* **Language & Framework:** C#, .NET, ASP.NET Core Web API
* **Database & ORM:** PostgreSQL 17, Npgsql.EntityFrameworkCore.PostgreSQL, Entity Framework Core 10 (Code-First Migrations)
* **Concurrency:** `System.Threading.Channels`, `BackgroundService`, `PeriodicTimer`
* **Testing:** xUnit, `Microsoft.EntityFrameworkCore.InMemory`

## Project Structure
* `AdTrackerApi/` — Main ASP.NET Core Web API project, EF Core context, and background queue worker.
* `AdTrackerApi.Tests/` — xUnit test suite verifying CTR calculations and budget logic.

## API Endpoints

| Method | Endpoint | Description |
| :--- | :--- | :--- |
| `POST` | `/api/campaigns` | Create a new ad campaign with a budget |
| `POST` | `/api/campaigns/events` | Queue an `Impression` or `Click` event (`202 Accepted`) |
| `GET` | `/api/campaigns/{id}/stats` | Get campaign spend, impressions, clicks, and CTR % |
| `GET` | `/api/campaigns/top?limit=5` | List active campaigns ordered by CTR (limit 1–50; zero impressions produce 0% CTR) |

Event timestamps are stored and returned as UTC. ISO 8601 timestamps with an offset are converted to UTC; timestamps without an offset are interpreted as UTC.

## How to Run
1. Start PostgreSQL 17 with Docker Compose:
   ```bash
   docker compose up -d postgres
   ```
2. Install the EF Core CLI if needed and apply the PostgreSQL migrations:
   ```bash
   dotnet tool install --global dotnet-ef --version 10.0.0
   dotnet ef database update --project AdTrackerApi
   ```
3. Run the API:
   ```bash
   dotnet run --project AdTrackerApi
   ```
   The default development connection is configured in `AdTrackerApi/appsettings.json`. Override it in other environments with `ConnectionStrings__DefaultConnection`; do not use the example local credentials in production.
4. Run unit tests:
   ```bash
   dotnet test
   ```

The initial SQLite migration has been replaced by a fresh PostgreSQL baseline. This creates a new PostgreSQL schema; it does not convert or copy data from an existing SQLite database.

## AI Multi-Agent Workflow
The agent definitions and repository-specific instructions are in `.github/agents/`:

* `dotnet-orchestrator.agent.md` coordinates feature work.
* `dotnet-coder.agent.md` implements API changes and verifies the solution build.
* `dotnet-reviewer.agent.md` reviews changes for correctness and .NET practices.
* `dotnet-tester.agent.md` creates and runs unit and integration tests.

The intended pipeline is implementation and build, code review, resolution of any blockers, then test creation and execution. Keep each role within the responsibilities described by its agent file.