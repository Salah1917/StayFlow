# StayFlow — Living Project Overview

> **Last Updated:** Phase 2 (Reused Core Modules: Auth, Users, Media, Notifications)  
> **Architecture:** ASP.NET Core 10 Modular Monolith (`net10.0`)  
> **Branch:** `feat/core-modules`

---

## 1. Purpose & High-Level Architecture

**StayFlow** is a production-grade stays marketplace backend built as an **ASP.NET Core 10 modular monolith**. All domain modules run in a single deployable host (`StayFlow.Api`) with strict module boundaries enforced at compile/test time via **NetArchTest** (`StayFlow.ArchitectureTests`).

### Architectural Rules
- **Strict Module Isolation:** Each module owns its own `DbContext` and database schema. Modules never query another module's tables directly and never reference each other or `StayFlow.Api`. Cross-module communication happens exclusively through public `I{Module}Api` interfaces, SharedKernel seam interfaces, or domain events (`MediatR` / Transactional Outbox).
- **Dual-Database Split:**
  - **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)** — `infra` schema (Outbox & Idempotency) and upcoming `listings`, `booking`, and `search` schemas (GIST spatial indexes, `geography(Point, 4326)`, `daterange` exclusion constraints).
  - **SQL Server** — `auth`, `users`, `media`, and `notifications` schemas (implemented in Phase 2), plus upcoming `payments`, `reviews`, `messaging`, and `analytics` schemas.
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
| Caching & Distributed Locking | Redis (`StackExchange.Redis`), `IMemoryCache` for short-lived profile caches |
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
│   ├── StayFlow.Api/                 # ASP.NET Core host, InfraDbContext, IdempotencyMiddleware, OTel, Hangfire, HealthChecks
│   └── Modules/
│       ├── Auth/                     # auth schema (SQL Server)
│       ├── Users/                    # users schema (SQL Server)
│       ├── Media/                    # media schema (SQL Server + MinIO + SkiaSharp)
│       └── Notifications/            # notifications schema (SQL Server + MailKit + Hangfire)
└── tests/
    ├── StayFlow.ArchitectureTests/   # NetArchTest module isolation & public API seam rules
    ├── StayFlow.UnitTests/           # Unit tests for SharedKernel, Api, Auth, Users, Media, Notifications
    └── StayFlow.IntegrationTests/    # PostGIS (postgis/postgis:16-3.4) Testcontainers & end-to-end HTTP tests
```

---

## 4. Implemented Modules & Components

### Foundation (`StayFlow.SharedKernel` & `StayFlow.Api` — Phase 1)
- **SharedKernel:** `Entity<TId>`, `AggregateRoot<TId>`, `ValueObject`, `Money`, `Result`/`Error`, `Guard`, `PagedResult<T>`, `CorrelationIdMiddleware`, `ValidationBehavior<,>`, Transactional Outbox (`OutboxMessage`, `OutboxProcessor` with dead-letter & replay), `[RequiresIdempotency]` contracts, domain events (`AuthEvents`, `ListingEvents`, `BookingEvents`, `PaymentEvents`, `ReviewAndMessagingEvents`), and cross-module interfaces (`IUserAccountManager`, `IUserProfileSnapshotProvider`, `IHostListingsProvider`, `IHostResponseStatsProvider`, `IListingMediaGuard`, `IPayoutProvider`).
- **Host (`StayFlow.Api`):** Dual-DB + Redis + MinIO `/health` & `/ready`, `GlobalExceptionHandler`, `IdempotencyMiddleware` (`RedisIdempotencyLock` + PostgreSQL `infra.idempotency_records`), OpenTelemetry + Serilog + `/metrics`, Hangfire + `AdminOutboxController` (`GET /api/admin/outbox/dead-lettered`, `POST /api/admin/outbox/{id}/replay`), and `UsersEmailProviderAdapter`.

### Auth Module (`src/Modules/Auth`, `auth` schema — Phase 2)
- **Entities:** `AuthUser`, `AuthUserRole`, `RefreshToken`, `OtpCode`, `PasswordResetToken`, `LoginAttempt`.
- **Roles:** `guest`, `host`, `admin` (additive roles).
- **Endpoints (`AuthController`):**
  - `POST /api/auth/register` — always creates `guest`, rejects client-supplied `host`/`admin` with `422`, issues OTP, publishes `UserRegistered`.
  - `POST /api/auth/login`, `POST /api/auth/refresh` (rotation + reuse family revocation), `POST /api/auth/logout`, `POST /api/auth/logout-all`.
  - `POST /api/auth/verify-otp`, `POST /api/auth/resend-otp`, `POST /api/auth/forgot-password`, `POST /api/auth/reset-password`.
  - `POST /api/users/me/become-host` — verifies complete profile (`full_name`, `phone`, `avatar_url`) via `IUserProfileSnapshotProvider` (returns `422` with `missing_fields` if incomplete), additively grants `host` role, revokes old refresh tokens, returns fresh JWT + refresh cookie, publishes `HostActivated` (idempotent `200` if already host).
- **Cross-Module Contract:** `IAuthApi`, `IUserAccountManager` (`AuthAccountManager`).

### Users Module (`src/Modules/Users`, `users` schema — Phase 2)
- **Entities:** `UserProfile`, `UserProfileRole`, `HostProfile` (`about`, `languages`, `response_time_hint`, `work`, `location`, masked/tokenized `payout_method_*`), `VerificationRequest`, `UserAuditLogEntry`.
- **Caching:** `UserMeCache` (30s TTL for `GET /api/users/me`), `HostProfileCache` (5m TTL for `GET /api/hosts/{id}`), invalidated on edits/status/verification/activation.
- **Endpoints:**
  - `GET /api/users/me`, `PUT /api/users/me` (rejects email changes with `422`), `POST /api/users/me/verification` (`202 pending`).
  - `GET /api/hosts/{id}` (public; first name only, never exposes email/phone; reads listings/response stats via `IHostListingsProvider` and `IHostResponseStatsProvider` seams).
  - `PUT /api/hosts/me` (`Host` policy; `403` otherwise), `PUT /api/hosts/me/payout-method` (tokenized/masked reference only + `FakePayoutProvider : IPayoutProvider`).
  - `GET /api/admin/users`, `PUT /api/admin/users/{id}/status` (revokes Auth sessions, audit-logged, publishes `UserStatusChanged`), `PUT /api/admin/verifications/{id}` (sets `is_verified=true`, audit-logged, publishes `UserVerificationApproved`).
- **Handlers:** `UserRegisteredHandler`, `HostActivatedHandler`.

### Media Module (`src/Modules/Media`, `media` schema — Phase 2)
- **Entities:** `ImageAsset`, `ImageVariant`, `ListingPhoto` (`SortOrder`, `Caption`, `IsCover`).
- **Services:** `FileValidator` (JPEG/PNG/WebP magic-byte & 10 MB checks), `SkiaImageProcessor` (generates `thumbnail` 400px, `medium` 1024px, `large` 1920px JPEG variants and **strips all EXIF/GPS metadata**), `MinioObjectStorage` / `InMemoryObjectStorage`, `PermissiveListingMediaGuard` (default seam until Listings lands).
- **Endpoints:**
  - `POST /api/media/images` (authenticated image/avatar upload).
  - `POST /api/host/listings/{listingId}/photos` (enforces 30-photo cap -> `409`), `PUT /api/host/listings/{listingId}/photos/order` (first ID becomes cover), `PUT /api/host/listings/{listingId}/photos/{photoId}`, `DELETE /api/host/listings/{listingId}/photos/{photoId}` (blocks deletion below 5 photos on published listings -> `409`).

### Notifications Module (`src/Modules/Notifications`, `notifications` schema — Phase 2)
- **Entities:** `Notification`, `NotificationPreference`.
- **Services:** `MailKitEmailSender` / `InMemoryEmailSender`, `HangfireNotificationQueue` + `NotificationEmailJob` (`[AutomaticRetry(Attempts = 3, DelaysInSeconds = [30, 120, 300])]`), `IRealtimeNotificationPusher` (`NoOpRealtimeNotificationPusher` seam for Phase 6 SignalR), `UsersEmailProviderAdapter`.
- **Transactional Rule:** Transactional notifications (`Welcome`, `HostActivated`, `BookingHeld`, `BookingConfirmed`, `BookingExpired`, `BookingCancelled`, `BookingCompleted`, `EscrowReleased`, `PayoutCompleted`, `DisputeOpened`, `DisputeResolved`, `VerificationApproved`) cannot be disabled by user preferences; promotional emails respect opt-outs.
- **Event Handlers:** Covers `UserRegistered`, `HostActivated`, `UserVerificationApproved`, `ListingPublished`, `BookingHeld`, `BookingConfirmed`, `BookingExpired`, `BookingCancelled`, `BookingCompleted`, `EscrowReleased`, `PayoutCompleted`, `DisputeOpened`, `DisputeResolved`, `ReviewPublished`.
- **Endpoints:** `GET /api/notifications`, `PUT /api/notifications/{id}/read`, `PUT /api/notifications/read-all`, `GET/PUT /api/users/me/notification-settings`.

---

## 5. Planned Modules & Status

| Module | Database | Status |
|---|---|---|
| Foundation (`SharedKernel`, `Api`, Test Suites) | PostgreSQL (`infra`) + Dual-DB Ready | **Completed (Phase 1)** |
| `Auth` | SQL Server (`auth`) | **Completed (Phase 2)** |
| `Users` | SQL Server (`users`) | **Completed (Phase 2)** |
| `Media` | SQL Server (`media`) + MinIO | **Completed (Phase 2)** |
| `Notifications` | SQL Server (`notifications`) + MailKit/Hangfire | **Completed (Phase 2)** |
| `Listings` | PostgreSQL + PostGIS (`listings`) | Planned (Phase 3) |
| `Booking` | PostgreSQL (`booking`) | Planned (Phase 4) |
| `Payments` | SQL Server (`payments`) | Planned (Phase 5) |
| `Search` | PostgreSQL + PostGIS (`search`) | Planned (Phase 6) |
| `Reviews` | SQL Server (`reviews`) | Planned (Phase 6) |
| `Messaging` | SQL Server (`messaging`) + SignalR/Redis | Planned (Phase 6) |
| `Analytics` | SQL Server (`analytics`) | Planned (Phase 6) |
