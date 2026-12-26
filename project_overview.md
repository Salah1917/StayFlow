# StayFlow — Living Project Overview

> **Last Updated:** Phase 7 + Local Development Startup Resilience (`fix/local-dev-startup`)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `fix/local-dev-startup`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All 11 domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces, SharedKernel seam interfaces, or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` (Outbox & Idempotency), `listings` (PostGIS `geography(Point, 4326)` + GIST index), `booking` (`bookings`, `booking_status_history`, `calendar_entries` + `btree_gist` exclusion constraint), and `search` (`listing_index` with GIST + GIN + B-tree indexes, `places`).
  - **SQL Server** — `auth`, `users`, `media`, `notifications`, `payments`, `reviews`, `messaging`, and `analytics` schemas.
- **Cross-Cutting Conventions:**
  - `snake_case` JSON serialization (`JsonNamingPolicy.SnakeCaseLower`) across controllers and minimal APIs.
  - RFC 7807 `ProblemDetails` with `trace_id` and `correlation_id` (`X-Request-Id`), zero stack traces outside Development.
  - `Result` / `Result<T>` and `Error` for domain/application outcomes; `FluentValidation` returning `422 Unprocessable Entity` with per-field errors.
  - `Money` value object storing integer minor units (`long Amount`) + 3-letter uppercase ISO-4217 `Currency` (never `float`/`double`).
  - `DateOnly` for stay dates; check-in/check-out deadlines evaluated in the listing's IANA time zone.

---

## 2. Tech Stack

| Layer | Technology |
|---|---|
| Runtime / Framework | .NET 10 (`net10.0`), ASP.NET Core 10 |
| Databases | PostgreSQL 16 + PostGIS (`Npgsql.EntityFrameworkCore.PostgreSQL`, NetTopologySuite), SQL Server (`Microsoft.EntityFrameworkCore.SqlServer`) |
| Caching, Backplane & Locking | Redis (`StackExchange.Redis`, `Microsoft.AspNetCore.SignalR.StackExchangeRedis`), `IMemoryCache` |
| Real-Time | SignalR (`/hubs/chat`, JWT `access_token` query string auth, per-user groups) |
| Object Storage & Imaging | MinIO (`Minio` SDK), `SkiaSharp` (resizing & EXIF/GPS stripping) |
| Email & Payments | MailKit (`MailKit` SMTP), Stripe-compatible `IPaymentGateway` / HMAC-SHA256 webhook verifier / `IRefundProcessor` / `IPayoutProvider` seams |
| Background Jobs | Hangfire (`Hangfire.AspNetCore`, `Hangfire.PostgreSql`, `Hangfire.SqlServer`, `Hangfire.InMemory` in `Development`/`Testing`) |
| Messaging / CQRS | MediatR 12.4.1 + FluentValidation 12.2.0 |
| Observability | Serilog (`UseSerilogRequestLogging` + structured named properties across all modules/jobs), OpenTelemetry (ASP.NET Core, HttpClient, EF Core, Npgsql, SqlClient, Redis, Hangfire, OTLP exporter), `prometheus-net` (`/metrics`) |
| Seeding | `tools/StayFlow.Seeder` (`Bogus`, PostgreSQL binary `COPY` + `SqlBulkCopy`) |
| API Docs & Architecture Docs | Swashbuckle / Swagger UI (Development), `README.md`, `docs/` (`SRS.md`, `architecture.md`, `database-schemas.md`, `search-benchmarks.md`, Mermaid diagrams) |
| Testing | xUnit, NSubstitute, NetArchTest.Rules, `Microsoft.AspNetCore.Mvc.Testing`, Testcontainers (`postgis/postgis:16-3.4`) |

---

## 3. Solution Structure

```text
StayFlow.sln
├── Directory.Build.props
├── Directory.Packages.props
├── global.json
├── xunit.runner.json
├── README.md                         # Recruiter-ready overview, architecture, guarantees, quickstart
├── project_overview.md               # Living project overview
├── docs/                             # Full SRS, architecture, schemas, PostGIS benchmarks & Mermaid diagrams
│   ├── README.md
│   ├── SRS.md
│   ├── architecture.md
│   ├── database-schemas.md
│   ├── search-benchmarks.md
│   └── diagrams/
│       ├── 01-architecture-and-topology.md
│       ├── 02-er-and-schemas.md
│       ├── 03-state-machines.md
│       └── 04-sequence-and-activity-diagrams.md
├── tools/
│   └── StayFlow.Seeder/              # Bogus + binary COPY / SqlBulkCopy (--demo & --listings 100000)
├── src/
│   ├── StayFlow.SharedKernel/        # Domain primitives, Money, Outbox, Idempotency contracts, Events, Cross-module seams
│   ├── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OTel, Hangfire, SignalR hub, adapters
│   └── Modules/
│       ├── Auth/                     # auth schema (SQL Server)
│       ├── Users/                    # users schema (SQL Server)
│       ├── Media/                    # media schema (SQL Server + MinIO + SkiaSharp)
│       ├── Notifications/            # notifications schema (SQL Server + MailKit + Hangfire)
│       ├── Listings/                 # listings schema (PostgreSQL + PostGIS)
│       ├── Booking/                  # booking schema (PostgreSQL + btree_gist)
│       ├── Payments/                 # payments schema (SQL Server)
│       ├── Search/                   # search schema (PostgreSQL + PostGIS)
│       ├── Reviews/                  # reviews schema (SQL Server)
│       ├── Messaging/                # messaging schema (SQL Server + SignalR + Redis)
│       └── Analytics/                # analytics schema (SQL Server)
└── tests/
    ├── StayFlow.ArchitectureTests/   # 5 NetArchTest rules (all 11 modules)
    ├── StayFlow.UnitTests/           # 280 unit tests across SharedKernel, Api, Seeder, and all 11 modules
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers, 50-way concurrency, payments & search tests
```

---

## 4. Implemented Modules & Components (Phases 1–7 Complete)

### Foundation (`StayFlow.SharedKernel` & `StayFlow.Api` — Phase 1)
- `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Money`, `Result`/`Error`, `Guard`, `PagedResult<T>`, `CorrelationIdMiddleware`, `ValidationBehavior<,>`, Transactional Outbox (`OutboxMessage`, `OutboxProcessor` with dead-letter & admin replay), `[RequiresIdempotency]` + `IdempotencyMiddleware`, OpenTelemetry, Serilog, `/metrics` (`PrometheusBookingMetrics`, `PrometheusEscrowMetrics`, `PrometheusSearchMetrics`, `PrometheusSignalRMetrics`), `/health`, `/ready`, Hangfire, and cross-module adapters (`UsersEmailProviderAdapter`, `MediaListingPhotosProvider`, `UsersHostSummaryProvider`, `SignalRNotificationPusherAdapter`).

### Core Modules (Phase 2)
- **Auth (`auth`):** `guest`/`host`/`admin` roles, OTP verification, refresh token rotation + reuse revocation, password reset, `POST /api/users/me/become-host`.
- **Users (`users`):** `GET/PUT /api/users/me` (30s cache), `HostProfile` (`PUT /api/hosts/me`, `GET /api/hosts/{id}` 5m cache), verification stub, payout-method stub (`FakePayoutProvider`, `UsersHostPayoutMethodReader`), admin user management.
- **Media (`media`):** `FileValidator`, `SkiaImageProcessor` (400px/1024px/1920px JPEG variants with EXIF/GPS stripped), `MinioObjectStorage`, `POST /api/media/images`, listing photo gallery (`POST/PUT/DELETE /api/host/listings/{id}/photos*`).
- **Notifications (`notifications`):** `MailKitEmailSender`, `HangfireNotificationQueue` + `NotificationEmailJob` (3 retries with backoff), `SignalRNotificationPusherAdapter`, 14 MediatR handlers, `GET/PUT /api/notifications*` and `/api/users/me/notification-settings`.

### Marketplace & Money Path (Phases 3, 4 & 5)
- **Listings (`listings`):** PostGIS `geography(Point, 4326)` + GIST index, 20 seeded `Amenity` items, `WishlistItem`, `ListingOwnerRequirement`, `ApproximateLocationCalculator`, publish checklist, soft delete protection, `ListingsSearchSource`.
- **Booking (`booking`):** `CalendarEntry` + `btree_gist` exclusion constraint `no_overlapping_entries` (`23P01` -> `409`), `PricingCalculator` + `IPricingStrategy`, `BookingStateMachine` + `BookingStatusHistory`, `CancellationPolicyCalculator`, `PaymentSucceededHandler`, `BookingLifecycleJobs`, `BookingCrossModuleSeams`.
- **Payments (`payments`):** `Payment` (`row_version`), append-only zero-sum `EscrowLedgerEntry` (`(payment_id, entry_type, source_event_id)` unique index), `PaymentStateMachine`, `POST /api/payments/checkout`, `POST /api/payments/webhook` (HMAC-SHA256 + `event_id` dedupe + outbox), `PaymentsLifecycleJobs` (escrow release + weekly payouts), host earnings/transactions/payouts, and disputes (`POST /api/bookings/{id}/report-issue`, `GET /api/admin/disputes`, `POST /api/admin/disputes/{id}/resolve`).

### Discovery & Engagement (Phase 6)
- **Search (`search`, PostgreSQL + PostGIS):** `search.listing_index` (GIST, GIN, B-tree) + `places`, MediatR sync handlers + `POST /api/admin/search/reindex`, `GET /api/search/listings` (radius `ST_DWithin` / viewport `ST_MakeEnvelope`, keyset cursor pagination, availability exclusion, page-only pricing, `search_query_duration_seconds`), `GET /api/search/map-pins`, `GET /api/places/suggest`.
- **Reviews (`reviews`, SQL Server):** Double-blind `Review` (`submitted` until both submit or 14d Hangfire job `reviews-publish-expired`), incremental `ListingRatingAggregate`, `ReviewReport`, moderation, `ReviewsListingRatingsProvider`.
- **Messaging (`messaging`, SQL Server + SignalR + Redis):** `Conversation` & `ChatMessage`, `ContactInfoMasker`, `MessagingRateLimiter` (20 msgs/10s), `ChatHub` (`/hubs/chat`), `MessagingHostResponseStatsProvider`, `MessagingThreadResolver`, `SignalRNotificationPusherAdapter`.
- **Analytics (`analytics`, SQL Server):** Event-driven read models (`DailyBookingMetric`, `ListingAnalyticsMetric`, `BookingProjectionRecord`) with 5m cache, `GET /api/host/analytics/overview`, `GET /api/host/listings/{id}/analytics`, `GET /api/admin/analytics`.

### Final Polish (Phase 7)
- **Seeder (`tools/StayFlow.Seeder`):** Bogus deterministic data generator + PostgreSQL binary `COPY` + `SqlBulkCopy` supporting `--demo` (5 hosts, 20 listings) and `--listings 100000` (100k listings across 16 cities, 500k strictly non-overlapping calendar entries, reviews, photos) + `--dry-run` + unit tests (`SeederTests`).
- **Cross-Cutting Logging Pass:** Added `UseSerilogRequestLogging` (`UserId` + `CorrelationId`), Outbox batch summary logs, Hangfire job start/completion/count/failure logs (`BookingLifecycleJobs`, `PaymentsLifecycleJobs`, `ReviewsLifecycleJobs`), `ChatHub` connection/disconnect/error logs, and structured named-property logs across all 11 modules with zero PII/secrets.
- **Local Development Startup Resilience:** `appsettings.Development.json` sets `ConnectionStrings:Redis` to `""` (in-memory SignalR + `InMemoryIdempotencyLock`) and `Hangfire:UseInMemoryStorage` to `true` (`false` default in `appsettings.json`); `Program.cs` selects `UseInMemoryStorage()` when enabled and wraps startup `IRecurringJobManager.AddOrUpdate` calls in a `Development`-only warning `try/catch` so `StayFlow.Api` boots cleanly without Redis or PostgreSQL while continuing to fail fast in non-Development environments.
- **Full Documentation Suite:** Added root `README.md`, `docs/README.md`, `docs/SRS.md`, `docs/architecture.md`, `docs/database-schemas.md`, `docs/search-benchmarks.md`, and 4 Mermaid diagram suites under `docs/diagrams/`.

---

## 5. Module Status Summary

| Module / Phase | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth`, `Users`, `Media`, `Notifications` | SQL Server + MinIO + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | **Completed (Phase 3)** |
| `Booking` | PostgreSQL (`booking` + `btree_gist`) | **Completed (Phases 3 & 4)** |
| `Payments` | SQL Server (`payments`) | **Completed (Phase 5)** |
| `Search`, `Reviews`, `Messaging`, `Analytics` | PostGIS (`search`) + SQL Server + SignalR/Redis | **Completed (Phase 6)** |
| `StayFlow.Seeder`, Logging Pass & Full `docs/` Suite | Bogus + Binary `COPY` + Mermaid + SRS | **Completed (Phase 7)** |
