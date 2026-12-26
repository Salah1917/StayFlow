# StayFlow — Living Project Overview

> **Last Updated:** Phase 5 (Payments & Escrow Module: Checkout, Stripe Webhooks, Double-Entry Ledger, State Machine, Payouts, Disputes)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `feat/payments-escrow`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces, SharedKernel seam interfaces, or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` (Outbox & Idempotency), `listings` (PostGIS `geography(Point, 4326)` + GIST index), `booking` (`bookings`, `booking_status_history`, `calendar_entries` + `btree_gist` exclusion constraint), and upcoming `search` schemas.
  - **SQL Server** — `auth`, `users`, `media`, `notifications`, and `payments` schemas, plus upcoming `reviews`, `messaging`, and `analytics` schemas.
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
│   ├── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OTel, Hangfire, Prometheus metrics, adapters
│   └── Modules/
│       ├── Auth/                     # auth schema (SQL Server)
│       ├── Users/                    # users schema (SQL Server)
│       ├── Media/                    # media schema (SQL Server + MinIO + SkiaSharp)
│       ├── Notifications/            # notifications schema (SQL Server + MailKit + Hangfire)
│       ├── Listings/                 # listings schema (PostgreSQL + PostGIS)
│       ├── Booking/                  # booking schema (PostgreSQL + btree_gist)
│       └── Payments/                 # payments schema (SQL Server)
└── tests/
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules (7 modules)
    ├── StayFlow.UnitTests/           # 268 unit tests across SharedKernel, Api, Auth, Users, Media, Notifications, Listings, Booking, Payments
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers, 50-way booking concurrency & payments tests
```

---

## 4. Implemented Modules & Components

### Foundation (`StayFlow.SharedKernel` & `StayFlow.Api` — Phase 1)
- `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Money`, `Result`/`Error`, `Guard`, `PagedResult<T>`, `CorrelationIdMiddleware`, `ValidationBehavior<,>`, Transactional Outbox (`OutboxMessage`, `OutboxProcessor` with dead-letter & admin replay), `[RequiresIdempotency]` + `IdempotencyMiddleware`, OpenTelemetry, Serilog, `/metrics` (`PrometheusBookingMetrics`, `PrometheusEscrowMetrics`), `/health`, `/ready`, Hangfire, and cross-module adapters.

### Auth, Users, Media & Notifications (Phase 2)
- **Auth (`auth` schema):** `guest`/`host`/`admin` roles, OTP verification, refresh token rotation + reuse revocation, password reset, `POST /api/users/me/become-host`.
- **Users (`users` schema):** `GET/PUT /api/users/me` (30s cache), `HostProfile` (`PUT /api/hosts/me`, `GET /api/hosts/{id}` 5m cache), verification stub, payout-method stub (`FakePayoutProvider`, `UsersHostPayoutMethodReader`), admin user management + `UserStatusChanged`.
- **Media (`media` schema):** `FileValidator`, `SkiaImageProcessor` (400px/1024px/1920px JPEG variants with EXIF/GPS stripped), `MinioObjectStorage`, listing photo gallery (`POST/PUT/DELETE /api/host/listings/{id}/photos*`).
- **Notifications (`notifications` schema):** `MailKitEmailSender`, `HangfireNotificationQueue` + `NotificationEmailJob`, `IRealtimeNotificationPusher` seam, 14 MediatR handlers, `GET/PUT /api/notifications*` and `/api/users/me/notification-settings`.

### Listings & Booking Modules (Phases 3 & 4)
- **Listings (`listings` schema):** PostGIS `geography(Point, 4326)` + GIST index, 20 seeded `Amenity` items, `WishlistItem`, `ListingOwnerRequirement`, `ApproximateLocationCalculator`, publish checklist, soft delete protection.
- **Booking (`booking` schema):** `CalendarEntry` + `btree_gist` exclusion constraint `no_overlapping_entries` (`23P01` -> `409`), `PricingCalculator` + `IPricingStrategy`, `BookingStateMachine` + `BookingStatusHistory`, `CancellationPolicyCalculator`, `PaymentSucceededHandler` (with late-payment calendar reacquisition & `PaymentRefundRequested`), `BookingLifecycleJobs`, `IBookingPaymentSeam` (checkout snapshot, hold extension, check-in window).

### Payments & Escrow Module (`src/Modules/Payments`, `payments` schema — SQL Server — Phase 5)
- **Entities (`InitialPayments` migration):** `Payment` (with SQL Server `row_version` optimistic concurrency), `EscrowLedgerEntry` (insert-only with unique index on `(payment_id, entry_type, source_event_id)`), `Refund`, `HostPayout`, `Dispute`, `WebhookEvent`.
- **Append-Only Double-Entry Escrow Ledger (`EscrowLedgerFactory`):**
  - Accounts: `GuestFundsHeld`, `HostPayablePending`, `HostPayableAvailable`, `PlatformRevenue`, `RefundsPayable`.
  - Every payment's ledger entries mathematically sum to `0` across accounts at every step (capture, partial/full refund allocation & disbursement, escrow release, payout). Host earnings are always computed directly from ledger sums.
- **Payment State Machine (`PaymentStateMachine`):**
  - States: `pending` -> `held` -> `release_scheduled` -> `released` -> `paid_out`, plus `on_hold`, `partially_refunded`, `refunded`, `failed` (`409 invalid_transition` on invalid/terminal changes).
- **Checkout & Stripe Webhook:**
  - `POST /api/payments/checkout`: reads `IBookingPaymentSeam` (`403` wrong guest, `409` expired/invalid), extends hold, creates/reuses PaymentIntent using `booking_id` idempotency key.
  - `POST /api/payments/webhook`: verifies HMAC-SHA256 `Stripe-Signature` (`400` on invalid), deduplicates `event_id` (`200 duplicate=true`), handles `payment_intent.succeeded` (enqueues `PaymentSucceeded` via outbox), `payment_intent.payment_failed`, and `charge.refunded` (enqueues `PaymentRefunded` via outbox).
- **Escrow Release, Host Earnings, Payouts & Disputes:**
  - `BookingCheckedInHandler` schedules release at `check_in + 24 hours`.
  - `PaymentsLifecycleJobs`: `payments-release-due-escrows` (every 15m; skips open disputes, sets `escrow_release_lag_seconds`, publishes `EscrowReleased`) and `payments-weekly-payouts` (weekly Sunday 03:00 UTC; checks `IHostPayoutMethodReader`, calls `IPayoutProvider.PayoutAsync`, alerts after 3 failures).
  - `BookingCancelledHandler` & `PaymentRefundRequestedHandler` process refunds via `IRefundProcessor` and write balanced reversing ledger entries.
  - Endpoints: `GET /api/host/earnings`, `GET /api/host/earnings/transactions`, `GET /api/host/payouts`, `POST /api/bookings/{id}/report-issue` (within 24h of check-in -> moves payment `on_hold`), `GET /api/admin/disputes`, `POST /api/admin/disputes/{id}/resolve` (`release`, `refund_full`, `refund_partial`).

---

## 5. Planned Modules & Status

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth`, `Users`, `Media`, `Notifications` | SQL Server + MinIO + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | **Completed (Phase 3)** |
| `Booking` (Calendar, Pricing & Booking Engine) | PostgreSQL (`booking`) | **Completed (Phases 3 & 4)** |
| `Payments` (Checkout, Webhook, Escrow Ledger, Payouts, Disputes) | SQL Server (`payments`) | **Completed (Phase 5)** |
| `Search` (PostGIS Radius/Viewport, Cursor Pagination, Map Pins) | PostgreSQL + PostGIS (`search`) | Planned (Phase 6) |
| `Reviews`, `Messaging` (SignalR), `Analytics` | SQL Server | Planned (Phase 6) |
