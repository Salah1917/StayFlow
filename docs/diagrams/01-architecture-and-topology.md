# 01 — Architecture & Topology Diagrams

## C4 Level 1 — System Context

```mermaid
flowchart LR
  Guest((Guest))
  Host((Host))
  Admin((Administrator))
  Stripe((Stripe Payments))
  Smtp((SMTP / MailKit))
  Minio((MinIO S3))

  Guest -->|"HTTPS REST + SignalR /hubs/chat"| API[StayFlow Modular Monolith<br/>ASP.NET Core 10]
  Host -->|"HTTPS REST + Host Dashboard"| API
  Admin -->|"HTTPS REST + /hangfire"| API
  Stripe -->|"Signed Webhooks"| API
  API -->|"PaymentIntents / Refunds"| Stripe
  API -->|"Async Email Jobs"| Smtp
  API -->|"Listing & Avatar Variants"| Minio
```

---

## C4 Level 2 — Modular Monolith & Dual-Database Split

```mermaid
flowchart TB
  subgraph HOST["StayFlow.Api (:8080)"]
    MW["Middleware Pipeline:<br/>ExceptionHandler -> X-Request-Id -> Serilog -> JWT/WS -> Idempotency -> RateLimit -> /metrics"]
    HUB["SignalR /hubs/chat"]
    OUTBOX["Transactional Outbox + Hangfire Worker"]
  end

  subgraph PG_MODS["PostgreSQL + PostGIS Modules"]
    LST["Listings<br/>listings schema"]
    BKG["Booking<br/>booking schema + btree_gist"]
    SRCH["Search<br/>search schema + GIST/GIN"]
  end

  subgraph SQL_MODS["SQL Server Modules"]
    AUTH["Auth<br/>auth schema"]
    USR["Users<br/>users schema"]
    MED["Media<br/>media schema"]
    NOT["Notifications<br/>notifications schema"]
    PAY["Payments<br/>payments schema"]
    REV["Reviews<br/>reviews schema"]
    MSG["Messaging<br/>messaging schema"]
    ANA["Analytics<br/>analytics schema"]
  end

  subgraph STORES["Infrastructure Stores"]
    PG[("PostgreSQL 16 + PostGIS<br/>infra, listings, booking, search, hangfire")]
    SQL[("SQL Server<br/>auth, users, media, notifications,<br/>payments, reviews, messaging, analytics")]
    RED[("Redis<br/>Idempotency Locks + SignalR Backplane")]
    MIN[("MinIO S3<br/>400/1024/1920px JPEG Variants")]
  end

  MW --> PG_MODS
  MW --> SQL_MODS
  MW --> HUB
  HUB --> MSG
  OUTBOX --> PG
  MW --> RED

  LST & BKG & SRCH --> PG
  AUTH & USR & MED & NOT & PAY & REV & MSG & ANA --> SQL
  MED --> MIN
  HUB <-->|"AddStackExchangeRedis"| RED
```

---

## Module Isolation & SharedKernel Seams

```mermaid
flowchart LR
  API["StayFlow.Api<br/>Composition Root & Adapters"]
  SK["StayFlow.SharedKernel<br/>Primitives, Money, Outbox, Events, Seams"]

  AUTH["Auth"] --> SK
  USR["Users"] --> SK
  MED["Media"] --> SK
  NOT["Notifications"] --> SK
  LST["Listings"] --> SK
  BKG["Booking"] --> SK
  PAY["Payments"] --> SK
  SRCH["Search"] --> SK
  REV["Reviews"] --> SK
  MSG["Messaging"] --> SK
  ANA["Analytics"] --> SK

  API --> AUTH & USR & MED & NOT & LST & BKG & PAY & SRCH & REV & MSG & ANA
```

---

## Event Bus, Outbox & SignalR Backplane Flow

```mermaid
flowchart LR
  PAY["Payments Module"] -->|"Enqueue PaymentSucceeded / PaymentRefunded"| OBX[("infra.outbox_messages")]
  BKG["Booking Module"] -->|"Enqueue BookingConfirmed"| OBX
  OBX -->|"Hangfire 1m + Enqueued Job"| PROC["OutboxProcessor<br/>5 retries -> dead_lettered"]
  PROC -->|"MediatR INotification + TraceParent"| BUS{{"MediatR In-Process Bus"}}

  LST["Listings"] -->|"ListingPublished/Updated/Unpublished"| BUS
  REV["Reviews"] -->|"ReviewPublished"| BUS
  BKG -->|"BookingHeld/Cancelled/CheckedIn/Completed"| BUS
  MSG["Messaging"] -->|"MessageSent"| BUS

  BUS --> SRCH["Search Index Sync"]
  BUS --> ANA["Analytics Read Models"]
  BUS --> NOT["Notifications (Email + SignalR Push)"]
  NOT -->|"IRealtimeNotificationPusher"| HUB["ChatHub (Redis Backplane)"]
  HUB -->|"user:{id} group"| CLIENTS(("Connected Clients"))
```
