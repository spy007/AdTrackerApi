#### AdTracker API (AdTech Event Ingestion & Analytics)

A high-throughput REST API built with **.NET 10** and **ASP.NET Core** for tracking ad impressions, clicks, campaign budgets, and real-time CTR metrics, integrated with a PostgreSQL 17 database and a structured multi-agent engineering workflow. 

#### Key Features & Tech Stack

* **Architecture:** .NET 10, ASP.NET Core Web API, PostgreSQL 17 (Npgsql.EntityFrameworkCore.PostgreSQL), and Docker Compose (postgres:17-alpine).
* **Concurrency & Processing:** Asynchronous event ingestion via System.Threading.Channels (202 Accepted) and a BackgroundService worker (PeriodicTimer) for batch flushing to PostgreSQL.
* **Analytics & Automation:** Real-time campaign budget enforcement, CTR calculations, ranked top-campaign queries (GET /api/campaigns/top), and UTC normalization for event timestamps.
* **Testing & AI Pipeline:** Covered with xUnit test suites and orchestrated by custom AI subagents (dotnet-orchestrator, dotnet-coder, dotnet-reviewer, dotnet-tester) in .github/agents/ to handle code generation, diff-based reviews, and automated verification.