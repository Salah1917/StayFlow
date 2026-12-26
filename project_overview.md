# StayFlow — Living Project Overview

> **Last Updated:** Phase 4 (Booking Engine: Quote, Holds, State Machine, Cancellations, Lifecycle Jobs, Request-to-Book)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `feat/booking-engine`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces, SharedKernel seam interfaces, or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` (Outbox & Idempotency), `listings` (PostGIS `geography(Point, 4326)` + GIST index), `booking` (`bookings`, `booking_status_history`, `calendar_entries` + `btree_gist` exclusion constraint), and upcoming `search` schemas.
  - **SQL Server** — `auth`, `users`, `media`, and `notifications` schemas, plus upcoming `payments`, `reviews`, `messaging`, and `analytics` schemas.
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
| Caching & Distributed Locking | Redis (`StackExchange.Redis`), `IMemoryCache` for short-lived profile/listing/amenity caches |
| Object Storage & Imaging | MinIO (`Minio` SDK), `SkiaSharp` (resizing & EXIF/GPS stripping) |
| Email | MailKit (`MailKit` SMTP) + Hangfire background retry jobs |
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
│   ├── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OTel, Hangfire, Prometheus metrics, adapters
│   └── Modules/
│       ├── Auth/                     # auth schema (SQL Server)
│       ├── Users/                    # users schema (SQL Server)
│       ├── Media/                    # media schema (SQL Server + MinIO + SkiaSharp)
│       ├── Notifications/            # notifications schema (SQL Server + MailKit + Hangfire)
│       ├── Listings/                 # listings schema (PostgreSQL + PostGIS)
│       └── Booking/                  # booking schema (PostgreSQL + btree_gist)
└── tests/
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules (6 modules)
    ├── StayFlow.UnitTests/           # 163 unit tests across SharedKernel, Api, Auth, Users, Media, Notifications, Listings, Booking
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers & 50-way booking concurrency integration tests
```

---

## 4. Implemented Modules & Components

### Foundation (`StayFlow.SharedKernel` & `StayFlow.Api` — Phase 1)
- `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Money`, `Result`/`Error`, `Guard`, `PagedResult<T>`, `CorrelationIdMiddleware`, `ValidationBehavior<,>`, Transactional Outbox (`OutboxMessage`, `OutboxProcessor` with dead-letter & admin replay), `[RequiresIdempotency]` + `IdempotencyMiddleware` (`RedisIdempotencyLock` + PostgreSQL `infra.idempotency_records`), OpenTelemetry, Serilog, `/metrics` (`PrometheusBookingMetrics`), `/health`, `/ready`, Hangfire, and cross-module adapters.

### Auth, Users, Media & Notifications (Phases 2)
- **Auth (`auth` schema):** `guest`/`host`/`admin` roles, OTP verification, refresh token rotation + reuse revocation, password reset, `POST /api/users/me/become-host`.
- **Users (`users` schema):** `GET/PUT /api/users/me` (30s cache), `HostProfile` (`PUT /api/hosts/me`, `GET /api/hosts/{id}` 5m cache), verification stub, payout-method stub (`FakePayoutProvider`), admin user management + `UserStatusChanged`.
- **Media (`media` schema):** `FileValidator`, `SkiaImageProcessor` (400px/1024px/1920px JPEG variants with EXIF/GPS stripped), `MinioObjectStorage`, listing photo gallery (`POST/PUT/DELETE /api/host/listings/{id}/photos*`).
- **Notifications (`notifications` schema):** `MailKitEmailSender`, `HangfireNotificationQueue` + `NotificationEmailJob` (3 retries with backoff), `IRealtimeNotificationPusher` seam, 14 MediatR handlers, `GET/PUT /api/notifications*` and `/api/users/me/notification-settings`.

### Listings Module (`src/Modules/Listings`, `listings` schema — PostgreSQL + PostGIS — Phase 3)
- `Listing` (PostGIS `geography(Point, 4326)` + GIST index, unique slug, validated IANA `time_zone`, soft delete `deleted_at`), 20 seeded `Amenity` items, `WishlistItem`, `ListingOwnerRequirement`, `ApproximateLocationCalculator`, `ListingsMediaGuard`, `ListingsHostListingsProvider`, `ListingsLookupProvider` (`GetAccessDetailsAsync` for exact address).

### Booking Module (`src/Modules/Booking`, `booking` schema — PostgreSQL — Phases 3 & 4)
- **Calendar & Concurrency:**
  - `CalendarEntry` (`booking.calendar_entries` with half-open `[)` `NpgsqlRange<DateOnly>` `daterange`) + raw SQL `btree_gist` exclusion constraint `no_overlapping_entries`.
  - PostgreSQL `23P01` exclusion violation mapped to `dates_unavailable` (`409 Conflict`) and increments `booking_conflicts_total`.
  - `ListingPricing` + pure `PricingCalculator` + pluggable `IPricingStrategy` (`EarlyBirdDiscountStrategy`, `LastMinuteDiscountStrategy`, `OccupancySurgeStrategy`) + `ListingBookingSettings`.
- **Booking Engine (`Booking`, `BookingStatusHistory` with `xmin` concurrency):**
  - `BookingStateMachine` + `BookingStatusHistory`: enforces all lifecycle transitions (`requested`, `pending_payment`, `confirmed`, `in_stay`, `completed`, `expired`, `declined`, `cancelled_by_guest`, `cancelled_by_host`) returning `409 invalid_transition` for terminal/invalid changes.
  - `CancellationPolicyCalculator`: pure refund calculation for `flexible`, `moderate`, and `strict` policies in the listing's IANA time zone using the booking's stored policy snapshot (guest service fee refunded only on 100% refunds; host cancellation issues 100% refund + records penalty).
  - **Late Payment Handling (`PaymentSucceededHandler`):** confirms `pending_payment`, ignores duplicate `confirmed`, attempts calendar reacquisition on `expired` bookings and publishes `PaymentRefundRequested` if dates were taken meanwhile; writes `BookingConfirmed` via transactional outbox.
  - **Host Ban Handling (`UserBannedCancelBookingsHandler`):** cancels future confirmed/pending bookings for banned hosts with full guest refunds and frees calendar dates.
  - **Hangfire Lifecycle Jobs (`BookingLifecycleJobs`):** `booking-expire-holds` (every 1m, increments `booking_holds_expired_total`), `booking-checkin-transitions` (every 15m, listing TZ), `booking-checkout-transitions` (every 15m, listing TZ), protected by `xmin` optimistic concurrency.
  - **Cross-Module Seams:** `IBookingPaymentSeam` (`GetForCheckoutAsync`, `ExtendHoldForCheckoutAsync`) for Phase 5 Payments; live `HasFutureBookingsAsync` in `BookingInfoProvider`.
  - **Endpoints:**
    - `POST /api/bookings/quote`, `POST /api/bookings` (`[RequiresIdempotency]`, `booking` rate limit)
    - `GET /api/bookings/me?status=upcoming|current|past|cancelled`, `GET /api/bookings/{id}`, `GET /api/bookings/{id}/listing-access`, `GET /api/bookings/{id}/cancellation-preview`, `POST /api/bookings/{id}/cancel`
    - `GET /api/host/reservations`, `POST /api/host/bookings/{id}/accept`, `POST /api/host/bookings/{id}/decline`
    - `GET /api/host/listings/{id}/calendar`, `GET /api/listings/{slug}/availability`, `POST/DELETE /api/host/listings/{id}/blocks`, `GET/PUT /api/host/listings/{id}/pricing`, `PUT /api/host/listings/{id}/booking-settings`

---

## 5. Planned Modules & Status

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth`, `Users`, `Media`, `Notifications` | SQL Server + MinIO + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | **Completed (Phase 3)** |
| `Booking` (Calendar, Pricing & Full Booking Engine) | PostgreSQL (`booking`) | **Completed (Phases 3 & 4)** |
| `Payments` (Checkout, Webhook, Escrow Ledger, Payouts, Disputes) | SQL Server (`payments`) | Planned (Phase 5) |
| `Search` (PostGIS Radius/Viewport, Cursor Pagination, Map Pins) | PostgreSQL + PostGIS (`search`) | Planned (Phase 6) |
| `Reviews`, `Messaging` (SignalR), `Analytics` | SQL Server | Planned (Phase 6) |
