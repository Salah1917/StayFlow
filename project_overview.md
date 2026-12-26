# StayFlow — Living Project Overview

> **Last Updated:** Phase 1 (Foundation)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `feat/foundation`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` schema (Outbox & Idempotency) and upcoming `listings`, `booking`, and `search` schemas (GIST spatial indexes, `geography(Point, 4326)`, `daterange` exclusion constraints).
  - **SQL Server** — upcoming `auth`, `users`, `payments`, `reviews`, `messaging`, `notifications`, and `analytics` schemas (reused and adapted from LMS).
- **Cross-Cutting Conventions:**
  - `snake_case` JSON serialization (`JsonNamingPolicy.SnakeCaseLower`) across controllers and minimal APIs.
  - RFC 7807 `ProblemDetails` with `trace_id` and `correlation_id` (`X-Request-Id`), zero stack traces outside Development.
  - `Result` / `Result<T>` and `Error` for domain/application outcomes; `FluentValidation` returning `422 Unprocessable Entity` with per-field errors.
  - `Money` value object storing integer minor units (`long Amount`) + 3-letter uppercase ISO-4217 `Currency` (never `float`/`double`).

---

## 2. Tech Stack

| Layer | Technology |
|---|---|
| Runtime / Framework | .NET 10 (`net10.0`), ASP.NET Core 10 |
| Databases | PostgreSQL 16 + PostGIS (`Npgsql.EntityFrameworkCore.PostgreSQL`, NetTopologySuite), SQL Server (`Microsoft.EntityFrameworkCore.SqlServer`) |
| Caching & Distributed Locking | Redis (`StackExchange.Redis`) |
| Background Jobs | Hangfire (`Hangfire.AspNetCore`, `Hangfire.PostgreSql`, `Hangfire.SqlServer`, `Hangfire.InMemory` in `Testing`) |
| Messaging / CQRS | MediatR 12.4.1 + FluentValidation 12.2.0 |
| Observability | Serilog, OpenTelemetry (ASP.NET Core, HttpClient, EF Core, Npgsql, SqlClient, Redis, Hangfire, OTLP exporter), `prometheus-net` (`/metrics`) |
| API Docs | Swashbuckle / Swagger UI (Development) |
| Testing | xUnit, NSubstitute, NetArchTest.Rules, `Microsoft.AspNetCore.Mvc.Testing`, Testcontainers (`postgis/postgis:16-3.4`) |

---

## 3. Solution Structure

```text
StayFlow.sln
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── xunit.runner.json
├── src/
│   ├── StayFlow.SharedKernel/        # Shared domain primitives, Result, Money, Outbox, Idempotency contracts, CorrelationIdMiddleware
│   └── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OpenTelemetry, Hangfire, HealthChecks, AdminOutboxController
└── tests/
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules
    ├── StayFlow.UnitTests/           # Unit tests for SharedKernel, Money, Outbox, IdempotencyMiddleware, AdminOutboxController
    └── StayFlow.IntegrationTests/    # Reusable PostGIS (postgis/postgis:16-3.4) Testcontainers fixture & HTTP integration tests
```

---

## 4. Implemented Components (Phase 1 — Foundation)

### `StayFlow.SharedKernel`
- **Domain Primitives:** `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `IDomainEvent`, `DomainEvent`, `DomainException`, `Money` (minor units + ISO-4217 currency code, arithmetic, comparisons, rounding).
- **Common & Contracts:** `Result`, `Result<T>`, `Error`, `ErrorType`, `Guard`, `PagedResult<T>`, `IClock` / `SystemClock`, `ICurrentUser`, `AccountStatus`, `IUserAccountManager`.
- **Correlation:** `ICorrelationContext`, `CorrelationContext` (`AsyncLocal`), `ICorrelationIdFactory`, `CorrelationIdMiddleware` (`X-Request-Id`).
- **Validation:** `ValidationBehavior<TRequest, TResponse>` (MediatR pipeline behavior executing FluentValidation validators).
- **Transactional Outbox (`StayFlow.SharedKernel.Outbox`):**
  - `OutboxMessage` entity (`Pending`, `Processed`, `DeadLettered` statuses; `RetryCount`, `LastError`, `DeadLetteredAt`, `NextRetryAt`, `TraceParent`, `TraceState`, `CorrelationId`).
  - `OutboxMessage.RecordFailure(...)` tracks retries with exponential backoff and moves to `DeadLettered` after `MaxRetries` (default `5`).
  - `OutboxMessage.Replay(...)` validates `DeadLettered` status and resets to `Pending`.
  - `OutboxProcessor` dispatches via MediatR, propagates W3C trace context (`ActivitySource("StayFlow.Outbox")`) and `CorrelationId`, and logs errors on dead-lettering.
  - `IOutboxStore`, `IOutboxEventSerializer`, `SystemTextOutboxEventSerializer`, `IOutboxJobScheduler`, `OutboxOptions`.
- **Idempotency Contracts (`StayFlow.SharedKernel.Idempotency`):**
  - `[RequiresIdempotency]` attribute for module controllers/endpoints without referencing `StayFlow.Api`.
  - `IdempotencyRecord`, `IIdempotencyStore`, `IIdempotencyLock`, `IIdempotencyLockHandle`.

### `StayFlow.Api`
- **Infrastructure Persistence (`InfraDbContext`, schema `infra` on PostgreSQL):**
  - `infra.outbox_messages` (indexed on `(status, next_retry_at)` and `dead_lettered_at`).
  - `infra.idempotency_records` (unique index on `(user_id, key)`, indexed on `expires_at`).
  - Initial migration: `20261226185602_InitialInfra`.
- **Reusable `IdempotencyMiddleware`:**
  - Enforces `Idempotency-Key` header on endpoints marked with `[RequiresIdempotency]`.
  - Missing header -> `400 Bad Request` (`ProblemDetails`).
  - Distributed in-flight lock via `RedisIdempotencyLock` (`SET NX PX` + Lua token-verified release; `InMemoryIdempotencyLock` fallback in `Testing`/when Redis omitted) -> `409 Conflict` with `Retry-After: 2`.
  - Replays stored `2xx`/`4xx` response (`Idempotent-Replayed: true`) when SHA-256 request hash matches; returns `422 Unprocessable Entity` on payload mismatch.
- **Health Checks & Diagnostics:**
  - `GET /` -> service metadata.
  - `GET /health` -> liveness (`self` tag `live`).
  - `GET /ready` -> readiness (`sqlserver`, `postgres`, `postgis`, `redis`, `minio`, tag `ready`).
  - `GET /metrics` -> Prometheus metrics (`prometheus-net` + custom counters/histograms in `StayFlowMetrics`).
- **Observability, Rate Limiting, Exception Handling & Hangfire:**
  - `GlobalExceptionHandler` -> RFC 7807 `ProblemDetails` with `trace_id` and `correlation_id`.
  - `OpenTelemetryExtensions` + `TracingMediatRBehavior<,>` -> end-to-end distributed tracing and runtime/HTTP metrics with OTLP export.
  - `RateLimitingExtensions` -> global (100/min), `auth` (10/min/IP), `booking` (20/min), `chat` (20/10s), `write` (60/min) returning `429` + `Retry-After`.
  - Hangfire server & `/hangfire` dashboard protected by `Admin` authorization policy; recurring outbox dispatcher job (`outbox-dispatch-pending`).
- **Admin Outbox Endpoints (`AdminOutboxController`, `[Authorize(Policy = "Admin")]`):**
  - `GET /api/admin/outbox/dead-lettered?page=1&page_size=20` -> paginated list of dead-lettered messages.
  - `POST /api/admin/outbox/{id}/replay` -> resets dead-lettered message to `pending`, enqueues Hangfire job, and audit-logs the admin action.

---

## 5. Planned Modules & Status

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth` | SQL Server (`auth`) | Planned |
| `Users` | SQL Server (`users`) | Planned |
| `Media` | SQL Server (`media`) + MinIO | Planned |
| `Listings` | PostgreSQL + PostGIS (`listings`) | Planned |
| `Booking` | PostgreSQL (`booking`) | Planned |
| `Payments` | SQL Server (`payments`) | Planned |
| `Search` | PostgreSQL + PostGIS (`search`) | Planned |
| `Reviews` | SQL Server (`reviews`) | Planned |
| `Messaging` | SQL Server (`messaging`) + SignalR/Redis | Planned |
| `Notifications` | SQL Server (`notifications`) + MailKit/SignalR | Planned |
| `Analytics` | SQL Server (`analytics`) | Planned |
