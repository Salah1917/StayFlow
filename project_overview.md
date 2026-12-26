# StayFlow — Living Project Overview

> **Last Updated:** Phase 6 + SignalR Redis startup resilience (`fix/signalr-redis-startup`)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `fix/signalr-redis-startup`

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
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules (all 11 modules)
    ├── StayFlow.UnitTests/           # 277 unit tests across SharedKernel, Api, and all 11 modules
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers, 50-way concurrency, payments & search tests
```

---

## 4. Implemented Modules & Components (All 11 Modules Complete)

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
- **Search (`search`, PostgreSQL + PostGIS):**
  - `ListingIndexEntry` (`search.listing_index`) with GIST on `location`, GIN on `amenity_ids`, B-tree on `base_price` and `avg_rating`, plus seeded `places` table (`IGeocodingService` + 24h cache).
  - Synced via MediatR handlers (`ListingPublished`, `ListingUpdated`, `ListingUnpublished`, `ReviewPublished`, `ListingPricingUpdated`, `ListingBookingSettingsUpdated`) + `POST /api/admin/search/reindex`.
  - `GET /api/search/listings` (radius `ST_DWithin` OR viewport `ST_MakeEnvelope`, excludes overlapping dates via `IBookingAvailabilitySeam`, keyset cursor pagination, approximate coordinates, `total_price` computed for page only, records `search_query_duration_seconds`).
  - `GET /api/search/map-pins` (capped at 500 with zoom grid clustering) and `GET /api/places/suggest?q=`.
- **Reviews (`reviews`, SQL Server):**
  - Double-blind `Review` (`submitted` until both guest & host submit or 14 days elapse), `ListingRatingAggregate` (incremental + recompute on moderation), `ReviewReport`, daily Hangfire job `reviews-publish-expired` (`02:00 UTC`), `ReviewsListingRatingsProvider : IListingRatingsProvider`.
  - Endpoints: `POST /api/bookings/{id}/reviews`, `GET /api/listings/{id}/reviews`, `GET /api/hosts/{id}/reviews`, `POST /api/reviews/{id}/response`, `POST /api/reviews/{id}/report`, `PUT /api/admin/reviews/{id}/status`.
- **Messaging (`messaging`, SQL Server + SignalR + Redis backplane):**
  - `Conversation` (unique `(guest_id, host_id, listing_id)`) & `ChatMessage` (idempotent on `(conversation_id, client_message_id)`), `ContactInfoMasker` (pre-booking email/phone masking via `IMessagingBookingSeam`), `MessagingRateLimiter` (20 msgs / 10s), `ChatHub` (`/hubs/chat`, `access_token` query auth, `user:{id}` groups, tracks `signalr_active_connections`), `MessagingHostResponseStatsProvider`, `MessagingThreadResolver`, and `SignalRNotificationPusherAdapter` (`NotificationReceived`).
  - SignalR Redis backplane (`AddStackExchangeRedis` in `MessagingServiceCollectionExtensions`) sets `AbortOnConnectFail = false` when `ConnectionStrings:Redis` is configured, while `appsettings.Development.json` sets `ConnectionStrings:Redis` to `""` so local development falls back cleanly to in-memory SignalR when Redis is not running.
  - REST endpoints: `POST/GET /api/conversations`, `GET /api/conversations/{id}/messages?before=&after=&limit=`.
- **Analytics (`analytics`, SQL Server):**
  - Event-driven read models (`DailyBookingMetric`, `ListingAnalyticsMetric`, `BookingProjectionRecord`) updated idempotently from `ListingPublished`, `ListingUnpublished`, `BookingConfirmed`, `BookingCancelled`, `BookingCompleted`, `EscrowReleased` with 5-minute `IAnalyticsCache`.
  - Endpoints: `GET /api/host/analytics/overview`, `GET /api/host/listings/{id}/analytics` (`403` non-owner), `GET /api/admin/analytics` (`403` non-admin).

---

## 5. Module Status Summary

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth`, `Users`, `Media`, `Notifications` | SQL Server + MinIO + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | **Completed (Phase 3)** |
| `Booking` | PostgreSQL (`booking` + `btree_gist`) | **Completed (Phases 3 & 4)** |
| `Payments` | SQL Server (`payments`) | **Completed (Phase 5)** |
| `Search`, `Reviews`, `Messaging`, `Analytics` | PostGIS (`search`) + SQL Server + SignalR/Redis | **Completed (Phase 6)** |
| Seeder, Final Logging Pass & SRS Docs | `tools/StayFlow.Seeder` + `docs/` | Deferred (Phase 7) |
