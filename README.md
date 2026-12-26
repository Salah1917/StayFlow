# StayFlow — Stays Marketplace Modular Monolith

A production-grade stays marketplace backend built as an **ASP.NET Core 10 (`net10.0`) modular monolith** with 11 isolated domain modules, **PostgreSQL + PostGIS** spatial search & exclusion-constrained calendars, **SQL Server** double-entry escrow ledgers, **SignalR + Redis** real-time messaging, **Hangfire + Transactional Outbox** background reliability, and **OpenTelemetry / Serilog / Prometheus** observability.

---

## Key Engineering Guarantees

| Guarantee | Mechanism | Verification |
|---|---|---|
| **Zero Double Bookings** | PostgreSQL `btree_gist` exclusion constraint (`EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&) WHERE (is_active)`) on half-open `[)` `daterange` entries (`guest_booking` + `host_block`), plus late-payment race recovery | 50-way parallel concurrency test (`StayFlow.IntegrationTests`, Testcontainers `postgis/postgis:16-3.4`) |
| **Double-Entry Zero-Sum Escrow Ledger** | Append-only `payments.escrow_ledger_entries` with `(payment_id, entry_type, source_event_id)` unique index, `row_version` concurrency, scheduled +24h release, disputes, and policy refunds | Property-based zero-sum invariant tests across capture, refunds, disputes, release, and payouts |
| **PostGIS Geo-Search at Scale** | Denormalized `search.listing_index` with `GIST` (`geography(Point, 4326)`), `GIN` (`integer[]` amenities), and B-tree indexes, keyset cursor pagination, and page-only `PricingCalculator` | `tools/StayFlow.Seeder` generating 100k listings + 500k calendar entries + PostGIS integration tests |
| **Strict Module Isolation** | Each module owns its own `DbContext` and database schema; zero cross-module references; communication strictly via `I{Module}Api` / SharedKernel seams / MediatR + Outbox | Enforced by **NetArchTest** (`StayFlow.ArchitectureTests`) |
| **Real-Time & Eventual Consistency** | SignalR `/hubs/chat` with `AddStackExchangeRedis` backplane, pre-booking contact masking, 20 msgs/10s rate limiting; Transactional Outbox with 5 retries, dead-lettering, and admin replay | Unit & integration coverage across Messaging, Notifications, Search, Reviews, and Analytics |

---

## Architecture Overview

```mermaid
flowchart TB
  Client(("Web / Mobile Clients")) -->|"HTTPS + JWT + SignalR /hubs/chat"| API["StayFlow.Api (:8080)<br/>CorrelationId · Serilog · Idempotency · RateLimits · Hangfire · OTel · /metrics"]

  subgraph PG_M["PostgreSQL + PostGIS (postgis/postgis:16-3.4)"]
    LST["Listings (listings)"]
    BKG["Booking (booking + btree_gist)"]
    SRCH["Search (search + GIST/GIN)"]
    INF["Infra (outbox + idempotency + hangfire)"]
  end

  subgraph SQL_M["SQL Server"]
    AUTH["Auth (auth)"]
    USR["Users (users)"]
    MED["Media (media)"]
    NOT["Notifications (notifications)"]
    PAY["Payments (payments)"]
    REV["Reviews (reviews)"]
    MSG["Messaging (messaging)"]
    ANA["Analytics (analytics)"]
  end

  API --> PG_M
  API --> SQL_M
  API <-->|"Locks + SignalR Backplane"| RED[("Redis")]
  MED --> MIN[("MinIO S3")]
```

---

## Module Map (11 / 11 Complete)

| Module | Store & Schema | Key Capabilities |
|---|---|---|
| **Auth** | SQL Server (`auth`) | Registration, OTP verification, BCrypt-12 login, lockout, rotating refresh token reuse detection, password reset, `become-host` |
| **Users** | SQL Server (`users`) | Profiles (30s cache), public host profile (5m cache), ID verification & payout-method stubs, admin status + audit log |
| **Media** | SQL Server (`media`) + MinIO | Magic-byte validation, SkiaSharp 400/1024/1920px variants with EXIF/GPS stripping, 30-photo gallery & cover order |
| **Notifications** | SQL Server (`notifications`) | MailKit SMTP via Hangfire retries, SignalR in-app push, preference opt-outs, 14 domain event handlers |
| **Listings** | PostGIS (`listings`) | `geography(Point, 4326)`, 20 seeded amenities, ~300m public location offset, publish checklist, soft delete, wishlists |
| **Booking** | PostgreSQL (`booking`) | `calendar_entries` exclusion constraint, dynamic pricing strategies, 15m holds, state machine, cancellation policies, lifecycle jobs |
| **Payments** | SQL Server (`payments`) | Checkout, HMAC-SHA256 Stripe webhooks + event dedupe, zero-sum escrow ledger, 24h post-check-in release, weekly payouts, disputes |
| **Search** | PostGIS (`search`) | `ST_DWithin` radius & `ST_MakeEnvelope` viewport search, keyset cursors, availability exclusion, map clustering, seeded `places` |
| **Reviews** | SQL Server (`reviews`) | Double-blind submission (14d window + daily Hangfire auto-publish), incremental aggregates, host responses, moderation |
| **Messaging** | SQL Server (`messaging`) + Redis | Conversations, `/hubs/chat` SignalR hub (`access_token` query auth), `clientMessageId` idempotency, pre-booking contact masking, response metrics |
| **Analytics** | SQL Server (`analytics`) | Event-driven read models (`daily_bookings`, `listing_metrics`), host overview & listing analytics, admin GMV/top cities (5m cache) |

---

## Build & Run

```bash
# Restore and build full solution (0 warnings, 0 errors)
dotnet build StayFlow.sln

# Run architecture boundary tests and unit tests
dotnet test tests/StayFlow.ArchitectureTests/StayFlow.ArchitectureTests.csproj
dotnet test tests/StayFlow.UnitTests/StayFlow.UnitTests.csproj

# Run full Testcontainers integration suite (requires Docker / PostGIS)
dotnet test tests/StayFlow.IntegrationTests/StayFlow.IntegrationTests.csproj
```

---

## Seeder (`tools/StayFlow.Seeder`)

Populate PostgreSQL (`listings`, `booking`, `search`) and SQL Server (`auth`, `users`, `media`, `reviews`) using `Bogus`, PostgreSQL binary `COPY`, and `SqlBulkCopy`:

```bash
# Demo dataset (5 hosts, 20 realistic listings, photos, bookings, reviews)
dotnet run --project tools/StayFlow.Seeder -- --demo

# Full 100k benchmark dataset (100,000 listings across 16 cities + 500,000 non-overlapping calendar entries)
dotnet run --project tools/StayFlow.Seeder -- --listings 100000 --batch-size 5000

# In-memory validation dry run (no database required)
dotnet run --project tools/StayFlow.Seeder -- --listings 100000 --dry-run
```

---

## Test Suite Breakdown

| Test Project | Coverage |
|---|---|
| `tests/StayFlow.ArchitectureTests` | **5 tests** — NetArchTest enforcement of strict module isolation, zero cross-module/API dependencies, SharedKernel purity, and all 11 `I{Module}Api` facades |
| `tests/StayFlow.UnitTests` | **280 tests** — Domain state machines, pricing strategies, cancellation boundaries, zero-sum escrow ledger property tests, Search/Reviews/Messaging/Analytics, Outbox, Idempotency, Seeder |
| `tests/StayFlow.IntegrationTests` | Real PostgreSQL + PostGIS (`postgis/postgis:16-3.4`) Testcontainers suite: 50-way parallel double-booking storm, half-open checkout/checkin transitions, Stripe webhook → escrow → release, and PostGIS radius/viewport search |

---

## Documentation

Full technical specifications, schemas, search benchmark guides, and Mermaid diagrams live in [`docs/`](docs/README.md):

- [Software Requirements Specification (SRS)](docs/SRS.md)
- [Architecture & Cross-Module Seams](docs/architecture.md)
- [Database Schema Inventory (12 Schemas)](docs/database-schemas.md)
- [PostGIS Search Benchmarks & `EXPLAIN ANALYZE`](docs/search-benchmarks.md)
- [Mermaid Diagrams (Topology, ER, State Machines, Sequences)](docs/diagrams/01-architecture-and-topology.md)
