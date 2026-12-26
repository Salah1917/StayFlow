# 03 — State Machine Diagrams

## Booking Lifecycle (`BookingStateMachine`)

All booking status transitions are validated exclusively through `BookingStateMachine` and append an immutable `BookingStatusHistory` record. Invalid transitions fail with `409 Conflict` (`invalid_transition`).

```mermaid
stateDiagram-v2
  [*] --> Requested : Request-to-Book (instant_book=false)
  [*] --> PendingPayment : Instant Book (15m hold)

  Requested --> PendingPayment : HostAccept
  Requested --> Declined : HostDecline
  Requested --> Expired : HoldExpired (24h)

  PendingPayment --> Confirmed : PaymentSucceeded
  PendingPayment --> CancelledByGuest : GuestCancel (0 refund)
  PendingPayment --> CancelledByHost : HostCancel
  PendingPayment --> Expired : HoldExpired (15m job)

  Expired --> Confirmed : Late PaymentSucceeded + Calendar Re-acquired
  note right of Expired
    If dates were taken meanwhile (23P01),
    remains Expired and emits PaymentRefundRequested.
  end note

  Confirmed --> InStay : CheckInReached (listing TZ)
  Confirmed --> CancelledByGuest : GuestCancel (policy refund)
  Confirmed --> CancelledByHost : HostCancel (100% refund + penalty)

  InStay --> Completed : CheckOutReached (listing TZ)
  InStay --> CancelledByGuest : GuestCancel (before checkout)
  InStay --> CancelledByHost : HostCancel (100% refund)

  Completed --> [*]
  Declined --> [*]
  CancelledByGuest --> [*]
  CancelledByHost --> [*]
```

---

## Payment & Escrow Lifecycle (`PaymentStateMachine`)

Every payment transition enforces `row_version` optimistic concurrency and posts balanced entries to `payments.escrow_ledger_entries` (always summing to zero across ledger accounts).

```mermaid
stateDiagram-v2
  [*] --> Pending : POST /api/payments/checkout

  Pending --> Held : WebhookSucceeded (payment_intent.succeeded)
  Pending --> Failed : WebhookFailed

  Held --> ReleaseScheduled : BookingCheckedIn (release_at = +24h)
  Held --> PartiallyRefunded : PartialRefund
  Held --> Refunded : FullRefund

  ReleaseScheduled --> Released : EscrowReleaseDue (no open dispute)
  ReleaseScheduled --> OnHold : DisputeOpened (<= 24h after check-in)
  ReleaseScheduled --> PartiallyRefunded : PartialRefund
  ReleaseScheduled --> Refunded : FullRefund

  OnHold --> Released : DisputeResolveRelease
  OnHold --> PartiallyRefunded : DisputeResolvePartialRefund
  OnHold --> Refunded : DisputeResolveFullRefund

  PartiallyRefunded --> Released : EscrowReleaseDue / DisputeResolveRelease
  PartiallyRefunded --> Refunded : FullRefund / DisputeResolveFullRefund

  Released --> PaidOut : PayoutCompleted (weekly job + payout method)

  PaidOut --> [*]
  Refunded --> [*]
  Failed --> [*]
```
