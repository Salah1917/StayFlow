# StayFlow Documentation

Comprehensive technical documentation, Software Requirements Specification (SRS), database schema references, PostGIS search benchmark guide, and Mermaid architecture/behavioral diagrams for the **StayFlow** ASP.NET Core 10 modular monolith.

---

## Core Documents

| Document | Scope |
|---|---|
| [SRS.md](SRS.md) | Complete Software Requirements Specification across all 11 domain modules, functional requirements (`FR-1` to `FR-12`), non-functional requirements (`NFR-1` to `NFR-6`), and system invariants |
| [architecture.md](architecture.md) | Modular monolith boundaries, dual-database split (PostgreSQL/PostGIS vs. SQL Server), cross-module seams, Transactional Outbox, Hangfire, SignalR + Redis backplane, caching, and request pipeline |
| [database-schemas.md](database-schemas.md) | Full schema, table, column, and index inventory across all 12 schemas (`infra`, `auth`, `users`, `listings`, `media`, `booking`, `payments`, `search`, `reviews`, `messaging`, `notifications`, `analytics`) |
| [search-benchmarks.md](search-benchmarks.md) | PostGIS GIST/GIN index design, `ST_DWithin` and `ST_MakeEnvelope` queries, keyset cursor pagination, seeder benchmark setup, and `EXPLAIN (ANALYZE, BUFFERS)` verification guide |

---

## Mermaid Diagrams

| Diagram Suite | Contents |
|---|---|
| [01 — Architecture & Topology](diagrams/01-architecture-and-topology.md) | C4 system context, container & dual-DB split, module isolation/adapter graph, MediatR + Outbox event bus, SignalR + Redis backplane |
| [02 — Entity-Relationship & Schemas](diagrams/02-er-and-schemas.md) | Complete Mermaid ER diagrams for all 12 schemas (`infra` + all 11 modules) |
| [03 — State Machines](diagrams/03-state-machines.md) | Booking lifecycle state machine (`BookingStateMachine`) and Payment/Escrow state machine (`PaymentStateMachine`) |
| [04 — Sequence & Activity Diagrams](diagrams/04-sequence-and-activity-diagrams.md) | 50-way concurrent booking & exclusion constraint, escrow hold-to-payout & dispute flow, double-blind review publishing, and PostGIS search + reindex |

---

## Quick Links

- Root overview & quickstart: [../README.md](../README.md)
- Living project status: [../project_overview.md](../project_overview.md)
- High-throughput dataset generator: [../tools/StayFlow.Seeder](../tools/StayFlow.Seeder)
