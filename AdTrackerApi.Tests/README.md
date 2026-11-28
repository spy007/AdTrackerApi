# AdTracker API (AdTech Event Ingestion & Analytics)

A high-throughput REST API built with **.NET** and **ASP.NET Core** for tracking ad impressions, clicks, campaign budgets, and real-time CTR metrics. Inspired by real-world AdTech data pipelines.

## Key Features
* **Asynchronous Event Ingestion (Producer-Consumer):** Uses `System.Threading.Channels` (`Channel<T>`) to accept ad events with `202 Accepted` without blocking on database I/O.
* **Background Batch Processing:** A `BackgroundService` worker (`PeriodicTimer`) flushes queued events to SQLite in batches every 3 seconds.
* **Automated Budget Enforcement:** Tracks campaign spend in real time and automatically pauses campaigns (`IsActive = false`) once the budget cap is reached.
* **Real-Time Analytics:** Aggregates impressions, clicks, remaining budget, and calculates **CTR (Click-Through Rate)** via Entity Framework Core.
* **Unit Tested:** Covered with **xUnit** tests using EF Core In-Memory database provider.

## Tech Stack
* **Language & Framework:** C#, .NET, ASP.NET Core Web API
* **Database & ORM:** SQLite, Entity Framework Core (Code-First Migrations)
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

## How to Run
1. Apply database migrations:
   ```bash
   dotnet ef database update --project AdTrackerApi
   ```
2. Run the API:
   ```bash
   dotnet run --project AdTrackerApi
   ```
3. Run unit tests:
   ```bash
   dotnet test
   ```