# 04 — Sequence & Activity Diagrams

## 1. 50-Way Concurrent Booking & PostgreSQL Exclusion Constraint

```mermaid
sequenceDiagram
  autonumber
  participant G1 as Guest #1..#50 (Parallel)
  participant API as StayFlow.Api (Idempotency)
  participant BKG as BookingManager
  participant PG as PostgreSQL (booking.calendar_entries)
  participant OBX as MediatR / Outbox

  par 50 simultaneous POST /api/bookings for same dates
    G1->>API: POST /api/bookings + Idempotency-Key
    API->>BKG: CreateBookingAsync()
    BKG->>PG: BEGIN TRANSACTION
    BKG->>PG: INSERT booking (pending_payment, 15m hold)
    BKG->>PG: INSERT calendar_entries (stay_range = [check_in, check_out))
    Note over PG: EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&) WHERE (is_active)
    alt Winner (1 request)
      PG-->>BKG: COMMIT OK
      BKG->>OBX: Publish BookingHeld
      BKG-->>API: 201 Created
      API-->>G1: 201 Created
    else Losers (49 requests)
      PG-->>BKG: PostgresException 23P01 (exclusion_violation)
      BKG->>PG: ROLLBACK
      BKG->>BKG: booking_conflicts_total.Inc()
      BKG-->>API: 409 Conflict (dates_unavailable)
      API-->>G1: 409 Conflict
    end
  end
```

---

## 2. Escrow Hold-to-Payout & Dispute Flow

```mermaid
sequenceDiagram
  participant G as Guest
  participant API as StayFlow.Api
  participant PAY as PaymentsManager
  participant LED as EscrowLedger (SQL Server)
  participant BKG as BookingManager
  participant HF as Hangfire Jobs

  G->>API: POST /api/payments/checkout
  API->>PAY: CreateCheckoutAsync (extends hold)
  PAY-->>G: { payment_intent_id, client_secret }
  Note over PAY: Stripe webhook: payment_intent.succeeded
  PAY->>LED: +Gross GuestFundsHeld, -HostShare HostPayablePending, -Fee PlatformRevenuePending (Sum=0)
  PAY->>BKG: Outbox PaymentSucceeded -> BookingConfirmed

  HF->>BKG: Check-in job -> BookingCheckedIn
  BKG->>PAY: Schedule release_at = now + 24h (ReleaseScheduled)

  alt Guest opens dispute within 24h
    G->>API: POST /api/bookings/{id}/report-issue
    API->>PAY: Payment -> OnHold, emit DisputeOpened
    API->>PAY: POST /api/admin/disputes/{id}/resolve (release | refund_full | refund_partial)
    PAY->>LED: Post resolution ledger entries (Sum=0)
  else No dispute after 24h
    HF->>PAY: payments-release-due-escrows
    PAY->>LED: Move HostPayablePending -> HostPayableAvailable (Sum=0)
    PAY->>PAY: Payment -> Released, emit EscrowReleased
    HF->>PAY: payments-weekly-payouts
    PAY->>LED: Debit HostPayableAvailable, emit PayoutCompleted -> PaidOut
  end
```

---

## 3. Double-Blind Review Submission & 14-Day Auto-Publish

```mermaid
flowchart TD
  A["Booking reaches Completed"] --> B["14-day review window opens"]
  B --> C{"Participant submits POST /api/bookings/{id}/reviews?"}
  C -->|"After 14d or not completed"| D["Reject 422 review_window_closed / 403"]
  C -->|"Valid (ratings 1..5)"| E["Store Review with status='submitted' (hidden)"]
  E --> F{"Has the other party also submitted?"}
  F -->|Yes| G["Publish BOTH reviews atomically"]
  F -->|No| H["Keep hidden until day 14"]
  H --> I["Daily Hangfire job reviews-publish-expired (02:00 UTC)"]
  I --> G
  G --> J["Incrementally update reviews.listing_rating_aggregates"]
  J --> K["Emit ReviewPublished -> Search & Notifications"]
```

---

## 4. PostGIS Search & Event-Driven Index Sync

```mermaid
sequenceDiagram
  participant LST as Listings / Booking / Reviews
  participant MED as MediatR Bus
  participant IDX as SearchIndexSyncHandlers
  participant DB as PostgreSQL (search.listing_index)
  participant G as Guest
  participant SRCH as SearchManager

  LST--)MED: ListingPublished / Updated / PricingUpdated / ReviewPublished
  MED->>IDX: Upsert / patch row in search.listing_index
  IDX->>DB: Update geography point, amenity_ids, base_price, avg_rating

  G->>SRCH: GET /api/search/listings?lat=30.04&lng=31.23&radius_km=10&amenities=1,5&check_in=...&check_out=...
  SRCH->>DB: ST_DWithin (GIST) + @> (GIN) + B-tree filters
  SRCH->>LST: IBookingAvailabilitySeam (exclude overlapping calendar_entries)
  SRCH->>SRCH: Keyset cursor slice (<= 50 rows)
  SRCH->>LST: CalculateTotalPricesAsync (page rows only)
  SRCH-->>G: Approximate coords + total_price + next_cursor + search_query_duration_seconds
```
