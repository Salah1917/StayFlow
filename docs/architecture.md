# Architecture — StayFlow Modular Monolith

## 1. Architectural Style & Module Boundaries

StayFlow is implemented as an **ASP.NET Core 10 (`net10.0`) modular monolith**. All 11 domain modules execute inside one deployable host (`StayFlow.Api`), while strict compile-time and test-time boundaries guarantee that modules never reference one another or `StayFlow.Api`.

- Every module lives under `src/Modules/{Module}` and references only `src/StayFlow.SharedKernel`.
- Every module owns an isolated `DbContext` and database schema; cross-schema SQL joins are forbidden.
- Cross-module collaboration uses **SharedKernel seam interfaces** (wired in `StayFlow.Api`), **public `I{Module}Api` facades**, or **MediatR `INotification` domain events** (with critical financial/booking transitions persisted in the **Transactional Outbox**).
- `tests/StayFlow.ArchitectureTests` enforces these invariants on every build via **NetArchTest.Rules**.

| Module | Responsibility | Database & Schema | Public Facade |
|---|---|---|---|
| **Auth** | Registration, OTP, BCrypt login, lockout, rotating refresh tokens, password reset, become-host | SQL Server (`auth`) | `IAuthApi` |
| **Users** | User profiles, host profiles, ID verification stub, payout method stub, admin status + audit log | SQL Server (`users`) | `IUsersApi` |
| **Media** | Magic-byte validation, SkiaSharp resizing (400/1024/1920px) + EXIF/GPS strip, MinIO storage, gallery order | SQL Server (`media`) | `IMediaApi` |
| **Notifications** | In-app notifications, preferences, MailKit emails via Hangfire retries, SignalR push | SQL Server (`notifications`) | `INotificationsApi` |
| **Listings** | Listing authoring, 20 seeded amenities, PostGIS point, publish checklist, soft delete, wishlists | PostgreSQL + PostGIS (`listings`) | `IListingsApi` |
| **Booking** | Calendar entries (`btree_gist` exclusion), dynamic pricing, quotes, holds, state machine, cancellations | PostgreSQL (`booking`) | `IBookingApi` |
| **Payments** | Stripe checkout & webhooks, append-only zero-sum escrow ledger, release/payout jobs, disputes | SQL Server (`payments`) | `IPaymentsApi` |
| **Search** | Denormalized PostGIS read model (`listing_index`), radius/viewport keyset search, map pins, places | PostgreSQL + PostGIS (`search`) | `ISearchApi` |
| **Reviews** | Double-blind reviews, 14-day auto-publish job, incremental rating aggregates, moderation | SQL Server (`reviews`) | `IReviewsApi` |
| **Messaging** | Conversations, SignalR `/hubs/chat` + Redis backplane, pre-booking contact masking, response stats | SQL Server (`messaging`) | `IMessagingApi` |
| **Analytics** | Event-projected read models (`daily_bookings`, `listing_metrics`), host & admin dashboards (5m cache) | SQL Server (`analytics`) | `IAnalyticsApi` |

---

## 2. Dual-Database Split

StayFlow intentionally uses two database engines inside one monolith to match domain strengths without microservices overhead:

- **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)**:
  - `infra`: `outbox_messages`, `idempotency_records`, Hangfire storage (`Hangfire.PostgreSql`).
  - `listings`: `geography(Point, 4326)` with GIST index.
  - `booking`: `daterange` with `btree_gist` exclusion constraint (`no_overlapping_entries`).
  - `search`: `listing_index` with GIST (`location`), GIN (`amenity_ids`), and B-tree (`base_price`, `avg_rating`) indexes.
- **SQL Server**:
  - `auth`, `users`, `media`, `notifications`, `payments`, `reviews`, `messaging`, `analytics`.

---

## 3. Synchronous Cross-Module Seams

Cross-module reads flow through `StayFlow.SharedKernel` interfaces implemented either directly by the owning module (registered in DI via `Add{Module}Module`) or by lightweight adapter classes in `StayFlow.Api/Infrastructure`:

| Consumer | Seam Interface | Provider / Adapter |
|---|---|---|
| `Booking`, `Messaging`, `Analytics`, `Search` | `IListingLookupProvider`, `IListingSearchSource` | `Listings` (`ListingLookupProvider`, `ListingsSearchSource`) |
| `Listings` | `IListingPhotosProvider`, `IHostSummaryProvider`, `IListingRatingsProvider`, `IListingBookingInfoProvider` | `StayFlow.Api` adapters + `Reviews` (`ReviewsListingRatingsProvider`) + `Booking` |
| `Booking` | `IConversationThreadResolver`, `IBookingMetrics` | `Messaging` (`MessagingThreadResolver`), `StayFlow.Api` (`PrometheusBookingMetrics`) |
| `Payments` | `IBookingPaymentSeam`, `IHostPayoutMethodReader`, `IEscrowMetrics` | `Booking` (`BookingManager`), `Users` (`UsersHostPayoutMethodReader`), `StayFlow.Api` |
| `Search` | `IBookingAvailabilitySeam`, `IListingRatingsProvider`, `ISearchMetrics` | `Booking` (`BookingCrossModuleSeams`), `Reviews`, `StayFlow.Api` |
| `Reviews` | `IBookingReviewSeam` | `Booking` (`BookingCrossModuleSeams`) |
| `Messaging` | `IMessagingBookingSeam`, `ISignalRMetrics` | `Booking` (`BookingCrossModuleSeams`), `StayFlow.Api` |
| `Analytics` | `IHostResponseStatsProvider`, `IHostUpcomingCheckInsProvider` | `Messaging` (`MessagingHostResponseStatsProvider`), `Booking` (`BookingCrossModuleSeams`) |
| `Notifications` | `IUserEmailProvider`, `IRealtimeNotificationPusher` | `StayFlow.Api` (`UsersEmailProviderAdapter`, `SignalRNotificationPusherAdapter`) |
| `Users` | `IUserAccountManager`, `IHostListingsProvider`, `IHostResponseStatsProvider` | `Auth` (`AuthAccountManager`), `Listings`, `Messaging` |

---

## 4. Asynchronous Events, Outbox & Background Jobs

### 4.1 Critical Events via Transactional Outbox

`PaymentSucceeded`, `PaymentRefunded`, and `BookingConfirmed` are persisted to `infra.outbox_messages` alongside state changes, carrying `CorrelationId`, `TraceParent`, and `TraceState` for end-to-end OpenTelemetry & Serilog correlation. `OutboxProcessor` dispatches via MediatR, retries up to 5 times with exponential backoff, and dead-letters failures for admin inspection/replay (`GET /api/admin/outbox/dead-lettered`, `POST /api/admin/outbox/{id}/replay`).

### 4.2 In-Process MediatR Domain Events

`UserRegistered`, `OtpRequested`, `PasswordResetRequested`, `HostActivated`, `UserVerificationApproved`, `UserStatusChanged`, `ListingPublished`, `ListingUpdated`, `ListingUnpublished`, `ListingPricingUpdated`, `ListingBookingSettingsUpdated`, `BookingHeld`, `BookingCancelled`, `BookingExpired`, `BookingCheckedIn`, `BookingCompleted`, `PaymentRefundRequested`, `EscrowReleased`, `PayoutCompleted`, `DisputeOpened`, `DisputeResolved`, `ReviewPublished`, `MessageSent`.

### 4.3 Hangfire Recurring Jobs

| Job ID | Schedule | Handler | Purpose |
|---|---|---|---|
| `outbox-dispatch-pending` | `*/1 * * * *` | `OutboxProcessor.ProcessPendingBatchAsync` | Dispatches pending outbox events |
| `booking-expire-holds` | `*/1 * * * *` | `BookingLifecycleJobs.ExpireHoldsAsync` | Expires unpaid holds & frees calendar |
| `booking-checkin-transitions` | `*/15 * * * *` | `BookingLifecycleJobs.ProcessCheckInsAsync` | Moves `confirmed` → `in_stay` in listing TZ |
| `booking-checkout-transitions` | `*/15 * * * *` | `BookingLifecycleJobs.ProcessCheckOutsAsync` | Moves `in_stay` → `completed` in listing TZ |
| `payments-release-due-escrows` | `*/15 * * * *` | `PaymentsLifecycleJobs.ReleaseDueEscrowsAsync` | Releases due `release_scheduled` escrows |
| `payments-weekly-payouts` | `0 3 * * 0` | `PaymentsLifecycleJobs.RunWeeklyPayoutsAsync` | Executes weekly host payouts |
| `reviews-publish-expired` | `0 2 * * *` | `ReviewsLifecycleJobs.PublishExpiredReviewsAsync` | Publishes single-sided reviews after 14d |

---

## 5. Caching & Real-Time Scaling

| Cache | Owner | TTL | Invalidation |
|---|---|---|---|
| Current user profile | `Users` | 30s | On `PUT /api/users/me` or status change |
| Public host profile | `Users` | 5m | On host profile update / listing publish |
| Amenities catalog | `Listings` | 1h | Static migration seed |
| Public listing detail | `Listings` | 5m | On `ListingUpdated`, `ListingUnpublished`, `ReviewPublished` |
| Place suggestions | `Search` | 24h | Per normalized query string |
| Host & admin analytics | `Analytics` | 5m | Admin cache invalidated on projection writes |

Real-time chat and notifications use SignalR mapped at `/hubs/chat` with `AddStackExchangeRedis` (`stayflow:signalr:` channel prefix) so `user:{id}` groups work across horizontally scaled API replicas.

---

## 6. HTTP Request Pipeline (`StayFlow.Api/Program.cs`)

1. `UseExceptionHandler` → RFC 7807 `ProblemDetails` (`trace_id`, zero stack traces outside Development)
2. `CorrelationIdMiddleware` → assigns/propagates `X-Request-Id` and pushes `CorrelationId` into Serilog `LogContext`
3. `UseSerilogRequestLogging` → structured request log (`Method`, `Path`, `StatusCode`, `Elapsed`, `UserId`, `CorrelationId`)
4. `UseStatusCodePages`
5. `UseAuthentication` (JWT Bearer with WebSocket `access_token` query extraction on `/hubs`)
6. `UseAuthorization` (`Guest`, `Host`, `Admin`, `ListingOwnerRequirement`)
7. `IdempotencyMiddleware` (Redis distributed in-flight lock + `infra.idempotency_records` replay/mismatch `422`)
8. `UseRateLimiter` (global, `auth`, `booking`, `chat` policies returning `429` + `Retry-After`)
9. `UseHttpMetrics` (`/metrics` Prometheus endpoint)
10. Controllers + `MapHub<ChatHub>("/hubs/chat")` + `/hangfire` + `/health` + `/ready`
