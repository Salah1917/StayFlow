# StayFlow — Living Project Overview

> **Last Updated:** Phase 3 (Listings Module & Booking Calendar/Pricing Foundation)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `feat/listings-and-calendar`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces, SharedKernel seam interfaces, or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` (Outbox & Idempotency), `listings` (PostGIS `geography(Point, 4326)` + GIST index), `booking` (`daterange` + `btree_gist` exclusion constraint), and upcoming `search` schemas.
  - **SQL Server** — `auth`, `users`, `media`, and `notifications` schemas, plus upcoming `payments`, `reviews`, `messaging`, and `analytics` schemas.
- **Cross-Cutting Conventions:**
  - `snake_case` JSON serialization (`JsonNamingPolicy.SnakeCaseLower`) across controllers and minimal APIs.
  - RFC 7807 `ProblemDetails` with `trace_id` and `correlation_id` (`X-Request-Id`), zero stack traces outside Development.
  - `Result` / `Result<T>` and `Error` for domain/application outcomes; `FluentValidation` returning `422 Unprocessable Entity` with per-field errors.
  - `Money` value object storing integer minor units (`long Amount`) + 3-letter uppercase ISO-4217 `Currency` (never `float`/`double`).
  - `DateOnly` for stay dates and calendar ranges.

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
│   ├── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OTel, Hangfire, cross-module adapters
│   └── Modules/
│       ├── Auth/                     # auth schema (SQL Server)
│       ├── Users/                    # users schema (SQL Server)
│       ├── Media/                    # media schema (SQL Server + MinIO + SkiaSharp)
│       ├── Notifications/            # notifications schema (SQL Server + MailKit + Hangfire)
│       ├── Listings/                 # listings schema (PostgreSQL + PostGIS)
│       └── Booking/                  # booking schema (PostgreSQL + btree_gist)
└── tests/
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules (6 modules)
    ├── StayFlow.UnitTests/           # 81 unit tests across SharedKernel, Api, Auth, Users, Media, Notifications, Listings, Booking
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers & end-to-end HTTP tests
```

---

## 4. Implemented Modules & Components

### Foundation (`StayFlow.SharedKernel` & `StayFlow.Api` — Phase 1)
- `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Money`, `Result`/`Error`, `Guard`, `PagedResult<T>`, `CorrelationIdMiddleware`, `ValidationBehavior<,>`, Transactional Outbox (`OutboxMessage`, `OutboxProcessor` with dead-letter & admin replay), `[RequiresIdempotency]` + `IdempotencyMiddleware` (`RedisIdempotencyLock` + PostgreSQL `infra.idempotency_records`), OpenTelemetry, Serilog, `/metrics`, `/health`, `/ready`, Hangfire, and host adapters (`UsersEmailProviderAdapter`, `MediaListingPhotosProvider`, `UsersHostSummaryProvider`).

### Auth Module (`src/Modules/Auth`, `auth` schema — Phase 2)
- Registration (`guest` only; rejects client-supplied `host`/`admin` with `422`), login, refresh token rotation + reuse revocation, OTP verification, password reset, and `POST /api/users/me/become-host` (additive `host` role, complete profile check, fresh token pair, `HostActivated` event).

### Users Module (`src/Modules/Users`, `users` schema — Phase 2)
- Profiles (`GET/PUT /api/users/me` with 30s cache, rejects email edits with `422`), `HostProfile` (`PUT /api/hosts/me`, `GET /api/hosts/{id}` 5m cache with first name only), verification stub (`POST /api/users/me/verification`, `PUT /api/admin/verifications/{id}`), payout method stub (`PUT /api/hosts/me/payout-method` + `FakePayoutProvider`), and admin user management (`GET /api/admin/users`, `PUT /api/admin/users/{id}/status`).

### Media Module (`src/Modules/Media`, `media` schema — Phase 2)
- Magic-byte validation (`FileValidator`), `SkiaImageProcessor` (400px/1024px/1920px JPEG variants with EXIF/GPS metadata stripped), `MinioObjectStorage`/`InMemoryObjectStorage`, `POST /api/media/images`, and listing photo management (`POST/PUT/DELETE /api/host/listings/{listingId}/photos*` enforcing 30-photo cap and 5-photo published minimum).

### Notifications Module (`src/Modules/Notifications`, `notifications` schema — Phase 2)
- `GET /api/notifications`, `PUT /api/notifications/{id}/read`, `PUT /api/notifications/read-all`, `GET/PUT /api/users/me/notification-settings`, `MailKitEmailSender`, `HangfireNotificationQueue` + `NotificationEmailJob` (3 retries with backoff), `IRealtimeNotificationPusher` seam, and 14 MediatR event handlers. Transactional emails cannot be disabled.

### Listings Module (`src/Modules/Listings`, `listings` schema — PostgreSQL + PostGIS — Phase 3)
- **Entities:** `Listing` (PostGIS `geography(Point, 4326)` with GIST index, unique slug, `ListingAddress`, `HouseRules`, validated IANA `time_zone`, soft delete `deleted_at`), `Amenity` (20 seeded amenities across `basics`, `safety`, `kitchen`, `outdoor`), `ListingAmenity`, `WishlistItem`.
- **Authorization & Privacy:** `ListingOwnerRequirement` / `ListingOwnerAuthorizationHandler` (`403` for non-owners); `ApproximateLocationCalculator` obscures public coordinates within ~140–260m and hides exact street address.
- **Caching:** `AmenitiesCache` (1h TTL), `PublicListingCache` (5m TTL, invalidated on `ListingUpdated`, `ListingPublished`, `ListingUnpublished`, `ListingPricingUpdated`, `ListingBookingSettingsUpdated`, `ReviewPublished`, `UserStatusChanged`).
- **Endpoints:**
  - `POST/GET /api/host/listings`, `GET/PUT/DELETE /api/host/listings/{id}` (delete blocked with `409` if future bookings exist), `PUT /api/host/listings/{id}/amenities`, `POST /api/host/listings/{id}/publish` (returns **all** failed checklist rules in `422`), `POST /api/host/listings/{id}/unpublish`.
  - `POST /api/admin/listings/{id}/unpublish` (mandatory reason + `ListingUnpublished`).
  - `GET /api/amenities`, `GET /api/listings/{slug}` (404 for draft/unpublished unless owner or admin; includes `is_wishlisted`).
  - `POST/DELETE /api/wishlists/{listingId}`, `GET /api/wishlists` (flags unpublished listings as `unavailable`).
- **Phase 2 Seams Wired:** `ListingsMediaGuard : IListingMediaGuard`, `ListingsHostListingsProvider : IHostListingsProvider`, `ListingsLookupProvider : IListingLookupProvider`.

### Booking Module — Calendar & Pricing Foundation (`src/Modules/Booking`, `booking` schema — PostgreSQL — Phase 3)
- **Entities & Constraint:**
  - `CalendarEntry` (`booking.calendar_entries` with half-open `[)` `daterange` via `NpgsqlRange<DateOnly>`, `guest_booking` | `host_block`).
  - Raw SQL migration `AddCalendarExclusionConstraint` installs `btree_gist` and `EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&) WHERE (is_active)`. `BookingCalendarRepository.IsExclusionViolation` maps PostgreSQL `23P01` to `dates_unavailable` (`409 Conflict`).
  - `ListingPricing` (base/weekend/seasonal/date overrides, weekly/monthly discounts, dynamic strategy parameters) and `ListingBookingSettings` (`min_nights`, `max_nights`, `advance_notice_days`, `booking_window_days`, `check_in_time`, `check_out_time`, `instant_book`).
- **Pure Pricing Engine:**
  - `PricingCalculator`: per-night priority `date_override` -> `seasonal_rule` -> `weekend_price` (Fri/Sat) -> `base_price`; weekly (`7–27`) or monthly (`28+`) discount (never stacked); deterministic pluggable `IPricingStrategy` pipeline (`EarlyBirdDiscountStrategy`, `LastMinuteDiscountStrategy`, `OccupancySurgeStrategy`).
- **Endpoints:**
  - `GET /api/host/listings/{id}/calendar?from=&to=` (max 366 days, expands ranges in memory), `GET /api/listings/{slug}/availability?from=&to=`.
  - `POST /api/host/listings/{id}/blocks`, `DELETE /api/host/listings/{id}/blocks/{blockId}`.
  - `GET/PUT /api/host/listings/{id}/pricing`, `PUT /api/host/listings/{id}/booking-settings`.
- **Cross-Module Contract:** `IBookingApi`, `BookingInfoProvider : IListingBookingInfoProvider`.

---

## 5. Planned Modules & Status

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth`, `Users`, `Media`, `Notifications` | SQL Server + MinIO + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | **Completed (Phase 3)** |
| `Booking` (Calendar, Exclusion Constraint & Pricing) | PostgreSQL (`booking`) | **Completed (Phase 3)** |
| `Booking` (Quote, Holds, State Machine, Cancellations, Jobs) | PostgreSQL (`booking`) | Planned (Phase 4) |
| `Payments` (Checkout, Webhook, Escrow Ledger, Payouts, Disputes) | SQL Server (`payments`) | Planned (Phase 5) |
| `Search` (PostGIS Radius/Viewport, Cursor Pagination, Map Pins) | PostgreSQL + PostGIS (`search`) | Planned (Phase 6) |
| `Reviews`, `Messaging` (SignalR), `Analytics` | SQL Server | Planned (Phase 6) |
