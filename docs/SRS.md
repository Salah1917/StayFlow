# SRS — StayFlow Modular Monolith

Software Requirements Specification for the **StayFlow** stays marketplace backend. Built as an **ASP.NET Core 10 (`net10.0`)** modular monolith with strict module boundaries enforced by **NetArchTest**, a dual-database persistence architecture (**PostgreSQL 16 + PostGIS** and **SQL Server**), Hangfire background orchestration, Transactional Outbox with dead-letter replay, and SignalR real-time messaging.

---

## 1. Introduction

### 1.1 Purpose

StayFlow manages the complete lifecycle of a short-term stays marketplace: user authentication and host onboarding, property listing authoring with spatial coordinates, real-time calendar availability and dynamic pricing, concurrency-safe reservations, double-entry escrow payments and disputes, PostGIS spatial search, double-blind reviews, real-time chat with contact masking, event-driven notifications, and host/platform analytics.

### 1.2 Scope

- **In Scope (11 Domain Modules + Host Foundation + Seeder):**
  - `StayFlow.SharedKernel`, `StayFlow.Api` (middleware, Transactional Outbox, Idempotency, Hangfire, OpenTelemetry, Serilog, Prometheus `/metrics`, `/health`, `/ready`).
  - Modules: `Auth`, `Users`, `Media`, `Notifications`, `Listings`, `Booking`, `Payments`, `Search`, `Reviews`, `Messaging`, `Analytics`.
  - Tooling: `tools/StayFlow.Seeder` (Bogus + PostgreSQL binary `COPY` + `SqlBulkCopy`).
- **Out of Scope / Documented Extensions:**
  - Real Stripe Connect bank transfers (`IPayoutProvider` uses `FakePayoutProvider` seam).
  - External government ID KYC provider (`VerificationRequest` uses admin approval stub).
  - Live external geocoding HTTP calls (`IGeocodingService` uses seeded `search.places` + 24h cache; Nominatim/Mapbox adapter is configuration-ready).

### 1.3 Definitions

| Term | Definition |
|---|---|
| **Module** | Self-contained domain slice under `src/Modules/{Name}` owning a dedicated `DbContext`, database schema, and public `I{Module}Api` facade |
| **Seam** | Interface in `StayFlow.SharedKernel` enabling cross-module calls without direct project references |
| **Outbox** | `infra.outbox_messages` table persisting critical domain events (`PaymentSucceeded`, `BookingConfirmed`, `PaymentRefunded`) before async Hangfire dispatch |
| **Minor Units** | Monetary amounts stored strictly as `long` integers (cents) alongside a 3-letter ISO-4217 `Currency` via the `Money` value object |

---

## 2. Functional Requirements

### FR-1 — Authentication & Identity (`Auth` — `auth` schema, SQL Server)

- **FR-1.1 Registration & Roles:** `POST /api/auth/register` creates a `Pending` identity with role `guest` (client-supplied privileged roles `host`/`admin` are rejected with `422`), hashes password with BCrypt (cost 12), and emits `UserRegistered` + `OtpRequested`.
- **FR-1.2 Email OTP Verification:** `POST /api/auth/verify-otp` and `resend-otp` validate hashed, expiring, attempt-limited OTP codes and activate the user.
- **FR-1.3 Login & Lockout:** `POST /api/auth/login` issues a 15-minute JWT access token and a 7-day rotating refresh token (SHA-256 hashed at rest, grouped by `family_id`). Five consecutive failed attempts lock the account for 15 minutes (`account_locked`).
- **FR-1.4 Refresh Rotation & Reuse Detection:** `POST /api/auth/refresh` rotates the refresh token; replaying a revoked token revokes the entire token family (`reuse_detected`).
- **FR-1.5 Logout & Password Reset:** `logout`, `logout-all`, `forgot-password`, and `reset-password` revoke tokens and consume single-use reset tokens.
- **FR-1.6 Become a Host:** `POST /api/users/me/become-host` requires a verified user with complete profile (`full_name`, `phone`, `avatar_url`), adds the additive `host` role, emits `HostActivated`, and returns fresh tokens (idempotent if already host).

### FR-2 — Users & Host Profiles (`Users` — `users` schema, SQL Server)

- **FR-2.1 Self Profile:** `GET /api/users/me` (30-second cache per user) and `PUT /api/users/me` (rejects email edits with `422`).
- **FR-2.2 Host Profile:** `PUT /api/hosts/me` (requires `Host` policy) updates bio, languages, response hint, work, and location; `GET /api/hosts/{id}` returns public first-name-only host summary, listings, ratings, and live `response_rate` (5-minute cache).
- **FR-2.3 Verification & Payout Method Stubs:** `POST /api/users/me/verification` stores pending ID reference (`202`), approved/rejected via `PUT /api/admin/verifications/{id}`; `PUT /api/hosts/me/payout-method` stores a tokenized/masked payout reference only (never raw bank details).
- **FR-2.4 Admin User Governance:** `GET /api/admin/users` (paginated/filtered) and `PUT /api/admin/users/{id}/status` audit-log every action; banning a user revokes refresh tokens, unpublishes listings, and cancels future host bookings with full guest refunds.

### FR-3 — Listings & Wishlists (`Listings` — `listings` schema, PostgreSQL + PostGIS)

- **FR-3.1 Authoring:** Hosts create (`POST /api/host/listings` → `draft` with unique slug) and edit (`PUT /api/host/listings/{id}`) listings with `geography(Point, 4326)`, validated lat/lng, IANA `time_zone`, house rules, and `cancellation_policy`. Non-owners receive `403` via `ListingOwnerRequirement`.
- **FR-3.2 Amenities:** `GET /api/amenities` returns 20 seeded amenities grouped by category (1h cache); `PUT /api/host/listings/{id}/amenities` replaces the set transactionally (`422` on unknown IDs).
- **FR-3.3 Publish Checklist & Soft Delete:** `POST /api/host/listings/{id}/publish` validates title, ≥50-char description, ≥5 photos, location, base price, cancellation policy, and host payout method, returning `422` with **all** failed rules at once or emitting `ListingPublished`. Unpublishing preserves existing bookings; `DELETE` soft-deletes (`deleted_at`) unless future bookings exist (`409`). Admin force-unpublish (`POST /api/admin/listings/{id}/unpublish`) requires a reason and notifies the host.
- **FR-3.4 Public Details & Privacy:** `GET /api/listings/{slug}` returns approximate coordinates (~300m offset via `ApproximateLocationCalculator`), cached 5 minutes in Redis/memory, and hides draft/unpublished listings (`404` except owner/admin).
- **FR-3.5 Wishlists:** `POST/DELETE /api/wishlists/{listingId}` (idempotent `204`) and `GET /api/wishlists`.

### FR-4 — Media & Photo Processing (`Media` — `media` schema, SQL Server + MinIO + SkiaSharp)

- **FR-4.1 Upload & Variants:** Validates JPEG/PNG/WebP by magic bytes (≤10 MB), strips EXIF/GPS metadata, and generates 400px (`thumbnail`), 1024px (`medium`), and 1920px (`large`) variants via `SkiaImageProcessor` stored in MinIO.
- **FR-4.2 Listing Gallery:** `POST/PUT/DELETE /api/host/listings/{id}/photos*` enforces max 30 photos per listing (`409`), full-list cover reordering (`sort_order = 0`), and prevents deleting below 5 photos on a published listing (`409`).

### FR-5 — Calendar, Pricing & Booking Engine (`Booking` — `booking` schema, PostgreSQL + `btree_gist`)

- **FR-5.1 Exclusion Constraint:** `booking.calendar_entries` stores half-open `[check_in, check_out)` `daterange` rows for both `guest_booking` and `host_block` under `EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&) WHERE (is_active)`. SQLSTATE `23P01` maps to `409 Conflict` (`dates_unavailable`).
- **FR-5.2 Calendar Views & Blocks:** `GET /api/host/listings/{id}/calendar` (max 366 days), `GET /api/listings/{slug}/availability`, `POST /api/host/listings/{id}/blocks`, and `DELETE .../blocks/{blockId}`.
- **FR-5.3 Deterministic Pricing Engine:** `PricingCalculator` resolves nightly rate (`DateOverride` → `SeasonalRule` → `WeekendPrice` → `BasePrice`), applies weekly (7–27 nights) or monthly (28+ nights, non-stacking) discounts, executes pluggable `IPricingStrategy` rules (early-bird, last-minute, occupancy surge), adds cleaning fee and guest service fee (12% default), and deducts host service fee (3% default).
- **FR-5.4 Booking Quote & Creation:** `POST /api/bookings/quote` and `POST /api/bookings` (requires `Idempotency-Key` header). Creation snapshots price, policy text/version, and listing time zone; creates `pending_payment` booking (15-min hold) + active `calendar_entries` row in one transaction; emits `BookingHeld`. Hosts cannot book their own listing (`403`).
- **FR-5.5 State Machine & Late-Payment Race:** All status transitions go through `BookingStateMachine` and append `booking_status_history`. When `PaymentSucceeded` arrives for an `expired` booking, Booking attempts to re-acquire the calendar entry; if taken (`23P01`), it emits `PaymentRefundRequested` for a full refund.
- **FR-5.6 Cancellation & Policies:** `CancellationPolicyCalculator` evaluates `flexible`, `moderate`, and `strict` policies in the listing's IANA time zone against the stored snapshot; host cancellation issues 100% refund + penalty flag.
- **FR-5.7 Trips, Access Guard & Jobs:** `GET /api/bookings/me`, `GET /api/bookings/{id}`, `GET /api/host/reservations`, `GET /api/bookings/{id}/listing-access` (`confirmed`/`in_stay` only, `403` otherwise), `POST /api/host/bookings/{id}/accept|decline`. Hangfire jobs expire holds (`*/1 * * * *`), transition check-ins (`*/15 * * * *`), and complete check-outs (`*/15 * * * *`) using optimistic concurrency (`xmin`).

### FR-6 — Payments, Escrow Ledger & Disputes (`Payments` — `payments` schema, SQL Server)

- **FR-6.1 Checkout & Webhooks:** `POST /api/payments/checkout` reads snapshot total from Booking, extends hold during 3DS, and creates idempotent Stripe `PaymentIntent`. `POST /api/payments/webhook` verifies HMAC-SHA256 signature, dedupes `event_id`, updates payment state, writes ledger entries, and enqueues `PaymentSucceeded`/`PaymentRefunded` via Outbox.
- **FR-6.2 Double-Entry Zero-Sum Escrow Ledger:** `payments.escrow_ledger_entries` is append-only (`(payment_id, entry_type, source_event_id)` unique index). Accounts (`GuestFundsHeld`, `HostPayablePending`, `HostPayableAvailable`, `PlatformRevenuePending`, `PlatformRevenueRecognized`, `RefundsPayable`) sum to **0** per payment at every lifecycle step.
- **FR-6.3 Escrow Release, Payouts & Earnings:** `BookingCheckedIn` schedules `release_at = occurred_at + 24h`. Hangfire (`payments-release-due-escrows`, `*/15 * * * *`) releases funds unless an open dispute exists. Weekly job (`payments-weekly-payouts`, `0 3 * * 0`) executes `IPayoutProvider` for hosts with configured payout methods and tracks failures (alerting after 3). Host endpoints: `GET /api/host/earnings`, `/transactions`, `/payouts`.
- **FR-6.4 Disputes:** Guests report issues within 24h of check-in (`POST /api/bookings/{id}/report-issue` → `on_hold` + `DisputeOpened`); admins resolve (`release`, `refund_full`, `refund_partial`) via `POST /api/admin/disputes/{id}/resolve` with audit logging.

### FR-7 — Spatial Search (`Search` — `search` schema, PostgreSQL + PostGIS)

- **FR-7.1 Denormalized Search Index:** `search.listing_index` maintains GIST (`location`), GIN (`amenity_ids`), and B-tree (`base_price`, `avg_rating`) indexes; synchronized via MediatR handlers (`ListingPublished`, `ListingUpdated`, `ListingUnpublished`, `ReviewPublished`, `ListingPricingUpdated`, `ListingBookingSettingsUpdated`) and batch rebuildable via `POST /api/admin/search/reindex`.
- **FR-7.2 Spatial & Filtered Search:** `GET /api/search/listings` accepts radius (`lat`, `lng`, `radius_km` ≤ 200 km via `ST_DWithin`) OR map viewport (`sw_lat`, `sw_lng`, `ne_lat`, `ne_lng` via `ST_MakeEnvelope` / `&&`), rejecting ambiguous or oversized filters with `422`. Excludes overlapping dates via `IBookingAvailabilitySeam`, matches all required amenities (`@>`), applies keyset cursor pagination, returns obscured coordinates, computes `total_price` for the returned page only, and records `search_query_duration_seconds`.
- **FR-7.3 Map Pins & Place Suggest:** `GET /api/search/map-pins` (500 cap + zoom-based grid clustering) and `GET /api/places/suggest?q=` (`IGeocodingService` + seeded `search.places` + 24h cache).

### FR-8 — Double-Blind Reviews (`Reviews` — `reviews` schema, SQL Server)

- **FR-8.1 Double-Blind Submission:** `POST /api/bookings/{id}/reviews` accepts 1–5 ratings from participants of `completed` bookings within 14 days of check-out. Submissions stay `submitted` (hidden) until both guest and host submit or the 14-day Hangfire job (`reviews-publish-expired`, `0 2 * * *`) publishes single-sided reviews.
- **FR-8.2 Incremental Aggregates & Moderation:** Publishing updates `listing_rating_aggregates` incrementally and emits `ReviewPublished`. `private_feedback` is excluded from public responses (`GET /api/listings/{id}/reviews`, `GET /api/hosts/{id}/reviews`). Hosts can respond once (`POST /api/reviews/{id}/response`); users can report (`POST /api/reviews/{id}/report`); admins hide/restore (`PUT /api/admin/reviews/{id}/status`) and recompute aggregates. `ReviewsListingRatingsProvider` backs `IListingRatingsProvider`.

### FR-9 — Real-Time Messaging & Contact Masking (`Messaging` — `messaging` schema, SQL Server + SignalR + Redis)

- **FR-9.1 Conversations REST API:** `POST /api/conversations` creates or reuses a thread per `(guest_id, host_id, listing_id)` (`422` on self-messaging); `GET /api/conversations` returns unread counts and linked booking status; `GET /api/conversations/{id}/messages?before=&after=&limit=` provides cursor-paginated history (`403` for non-participants).
- **FR-9.2 SignalR `/hubs/chat`:** Authenticates via `access_token` query parameter for WebSockets, joins `user:{id}` groups, supports `AddStackExchangeRedis` backplane, enforces participant checks on every call, tracks `signalr_active_connections`, saves messages DB-first (`SendMessage`, 2000-char max, `clientMessageId` idempotency, 20 msgs/10s rate limit), and supports `MarkRead` and `Typing`.
- **FR-9.3 Safety & Metrics:** `ContactInfoMasker` masks emails and phone numbers before a confirmed booking exists; `MessagingHostResponseStatsProvider` computes 30-day host response rate and median first-reply latency; `SignalRNotificationPusherAdapter` pushes `NotificationReceived`.

### FR-10 — Notifications (`Notifications` — `notifications` schema, SQL Server + MailKit + Hangfire)

- **FR-10.1 Event-Driven Delivery:** 14 MediatR handlers enqueue `NotificationEmailJob` (3 Hangfire retries with backoff) and push in-app notifications via SignalR. Transactional notifications bypass promotional opt-outs.
- **FR-10.2 Inbox & Preferences:** `GET /api/notifications`, `PUT /api/notifications/{id}/read`, `PUT /api/notifications/read-all`, `GET/PUT /api/users/me/notification-settings`.

### FR-11 — Host & Admin Analytics (`Analytics` — `analytics` schema, SQL Server)

- **FR-11.1 Event-Driven Read Models:** `AnalyticsProjectionHandlers` project `ListingPublished`, `ListingUnpublished`, `BookingConfirmed`, `BookingCancelled`, `BookingCompleted`, and `EscrowReleased` idempotently into `daily_bookings`, `listing_metrics`, and `booking_projections`.
- **FR-11.2 Dashboards (5-Min Cache):** `GET /api/host/analytics/overview` (net/gross revenue, bookings, booked nights, occupancy rate, ADR, average stay length, response rate, upcoming check-ins, daily trend), `GET /api/host/listings/{id}/analytics` (`403` non-owner), and `GET /api/admin/analytics` (GMV, platform revenue, active listings, cancellation rate, daily trend, top cities; `403` non-admin).

### FR-12 — Cross-Cutting API & Tooling (`StayFlow.Api` & `tools/StayFlow.Seeder`)

- **FR-12.1** Global exception handler → RFC 7807 `ProblemDetails` with `trace_id` and `X-Request-Id` correlation ID; `snake_case` JSON; `FluentValidation` → `422`.
- **FR-12.2** `[RequiresIdempotency]` middleware using Redis distributed lock + DB `infra.idempotency_records`.
- **FR-12.3** `GET /health` (liveness), `GET /ready` (PostgreSQL, PostGIS, SQL Server, Redis, MinIO), `GET /metrics` (Prometheus), `/hangfire` (Admin-only).
- **FR-12.4** `tools/StayFlow.Seeder` supports `--demo` (5 hosts, 20 listings) and `--listings <N>` (default `100000` listings + `500000` non-overlapping calendar entries via PostgreSQL binary `COPY` and `SqlBulkCopy`).

---

## 3. Non-Functional Requirements

| ID | Category | Requirement |
|---|---|---|
| **NFR-1** | **Concurrency & Data Integrity** | Zero overlapping active calendar entries per listing enforced at the PostgreSQL layer (`no_overlapping_entries`), verified by 50-way parallel concurrency test. |
| **NFR-2** | **Financial Correctness** | Zero-sum double-entry invariant across `payments.escrow_ledger_entries` per payment; integer minor units (`Money`) everywhere. |
| **NFR-3** | **Search Performance** | PostGIS GIST spatial index (`ST_DWithin` / `ST_MakeEnvelope`) + GIN amenity index + keyset pagination targeting **p95 < 150 ms** at 100,000 seeded listings. |
| **NFR-4** | **Module Isolation** | Zero cross-module project references, zero direct cross-schema queries, public `I{Module}Api` facades enforced by NetArchTest (`StayFlow.ArchitectureTests`). |
| **NFR-5** | **Observability & Security** | Serilog structured logging (named properties only, zero secrets/PII, `CorrelationId` + `UserId`), OpenTelemetry distributed tracing across HTTP/MediatR/Outbox/Hangfire/DBs, custom `prometheus-net` metrics, BCrypt-12 passwords, EXIF/GPS stripping on uploaded photos, pre-booking address & contact masking. |
| **NFR-6** | **Reliability** | Transactional Outbox with 5-retry exponential backoff, dead-letter tracking, and admin replay endpoints (`GET /api/admin/outbox/dead-lettered`, `POST /api/admin/outbox/{id}/replay`). |
