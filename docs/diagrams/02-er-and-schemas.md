# 02 — Entity-Relationship Diagrams (All 12 Schemas)

## PostgreSQL Schemas

### `infra` (`InfraDbContext` — Outbox & Idempotency)

```mermaid
erDiagram
  OUTBOX_MESSAGES {
    uuid id PK
    string event_type
    string payload
    string correlation_id
    string trace_parent
    string status
    int retry_count
    datetime next_retry_at
    datetime processed_at
    datetime dead_lettered_at
  }
  IDEMPOTENCY_RECORDS {
    uuid id PK
    string user_id
    string key
    string method
    string path
    string request_hash
    int status_code
    string response_body
    datetime expires_at
  }
```

### `listings` (`ListingsDbContext`)

```mermaid
erDiagram
  LISTINGS {
    uuid id PK
    uuid host_id
    string title
    string slug UK
    string property_type
    string room_type
    int max_guests
    geography location
    string time_zone
    string cancellation_policy
    string status
    datetime deleted_at
  }
  AMENITIES {
    int id PK
    string name
    string slug UK
    string category
  }
  LISTING_AMENITIES {
    uuid listing_id PK,FK
    int amenity_id PK,FK
  }
  WISHLIST_ITEMS {
    uuid id PK
    uuid user_id
    uuid listing_id
    datetime created_at
  }
  LISTINGS ||--o{ LISTING_AMENITIES : has
  AMENITIES ||--o{ LISTING_AMENITIES : tagged_on
  LISTINGS ||--o{ WISHLIST_ITEMS : saved_in
```

### `booking` (`BookingDbContext` + `btree_gist`)

```mermaid
erDiagram
  CALENDAR_ENTRIES {
    uuid id PK
    uuid listing_id
    daterange stay_range
    string kind
    uuid booking_id
    bool is_active
  }
  LISTING_PRICINGS {
    uuid listing_id PK
    bigint base_price
    bigint weekend_price
    bigint cleaning_fee
    jsonb seasonal_rules
    jsonb date_overrides
  }
  LISTING_BOOKING_SETTINGS {
    uuid listing_id PK
    int min_nights
    int max_nights
    int advance_notice_days
    int booking_window_days
    bool instant_book
  }
  BOOKINGS {
    uuid id PK
    uuid listing_id
    uuid guest_id
    uuid host_id
    date check_in
    date check_out
    string status
    string confirmation_code UK
    bigint total_amount
    string currency
    string cancellation_policy
    datetime hold_expires_at
    uint xmin
  }
  BOOKING_STATUS_HISTORY {
    uuid id PK
    uuid booking_id FK
    string from_status
    string to_status
    string actor
    datetime occurred_at
  }
  BOOKINGS ||--o{ BOOKING_STATUS_HISTORY : records
  BOOKINGS ||--o| CALENDAR_ENTRIES : reserves
```

### `search` (`SearchDbContext` — PostGIS Read Model)

```mermaid
erDiagram
  LISTING_INDEX {
    uuid listing_id PK
    string title
    string slug
    geography location
    string property_type
    string room_type
    int max_guests
    bigint base_price
    decimal avg_rating
    int rating_count
    int_array amenity_ids
    bool instant_book
  }
  PLACES {
    int id PK
    string name
    string country_code
    double lat
    double lng
    double sw_lat
    double sw_lng
    double ne_lat
    double ne_lng
  }
```

---

## SQL Server Schemas

### `auth` (`AuthDbContext`)

```mermaid
erDiagram
  USERS {
    uuid id PK
    string email UK
    string password_hash
    string full_name
    string status
    int failed_login_attempts
    datetime lockout_until
  }
  USER_ROLES {
    uuid user_id PK,FK
    string role PK
  }
  OTP_CODES {
    uuid id PK
    uuid user_id FK
    string code_hash
    int attempt_count
    datetime expires_at
  }
  REFRESH_TOKENS {
    uuid id PK
    uuid user_id FK
    uuid family_id
    string token_hash UK
    datetime revoked_at
  }
  PASSWORD_RESET_TOKENS {
    uuid id PK
    uuid user_id FK
    string token_hash UK
    datetime used_at
  }
  LOGIN_ATTEMPTS {
    uuid id PK
    uuid user_id
    string outcome
    datetime attempted_at
  }
  USERS ||--o{ USER_ROLES : has
  USERS ||--o{ OTP_CODES : verifies
  USERS ||--o{ REFRESH_TOKENS : holds
  USERS ||--o{ PASSWORD_RESET_TOKENS : resets
```

### `users` (`UsersDbContext`)

```mermaid
erDiagram
  PROFILES {
    uuid id PK
    string email UK
    string full_name
    string phone
    string avatar_url
    bool is_verified
    string status
  }
  HOST_PROFILES {
    uuid user_id PK,FK
    string about
    string languages
    string response_time_hint
    string payout_method_token
    string payout_method_label
  }
  VERIFICATION_REQUESTS {
    uuid id PK
    uuid user_id
    string document_type
    string status
    uuid reviewed_by_admin_id
  }
  USER_AUDIT_LOGS {
    uuid id PK
    uuid user_id
    uuid actor_id
    string action
    datetime created_at
  }
  PROFILES ||--o| HOST_PROFILES : extends
  PROFILES ||--o{ VERIFICATION_REQUESTS : submits
  PROFILES ||--o{ USER_AUDIT_LOGS : audited_on
```

### `media` & `notifications`

```mermaid
erDiagram
  IMAGES {
    uuid id PK
    uuid owner_id
    string content_type
    bigint size_bytes
    string original_object_key
  }
  IMAGE_VARIANTS {
    uuid id PK
    uuid image_asset_id FK
    string label
    int width
    int height
    string object_key
  }
  LISTING_PHOTOS {
    uuid id PK
    uuid listing_id
    uuid image_asset_id FK
    int sort_order
  }
  NOTIFICATIONS {
    uuid id PK
    uuid user_id
    string channel
    string type
    string status
    int retry_count
    datetime read_at
  }
  NOTIFICATION_PREFERENCES {
    uuid id PK
    uuid user_id UK
    bool email_enabled
    bool promotional_emails_enabled
  }
  IMAGES ||--o{ IMAGE_VARIANTS : generates
  IMAGES ||--o| LISTING_PHOTOS : attached_as
```

### `payments` (`PaymentsDbContext`)

```mermaid
erDiagram
  PAYMENTS {
    uuid id PK
    uuid booking_id UK
    uuid guest_id
    uuid host_id
    bigint gross_amount
    bigint host_share_amount
    bigint platform_fee_amount
    bigint refunded_amount
    string status
    string payment_intent_id UK
    datetime release_at
    rowversion row_version
  }
  ESCROW_LEDGER_ENTRIES {
    uuid id PK
    uuid payment_id FK
    uuid booking_id
    uuid host_id
    string account
    string entry_type
    string source_event_id
    bigint amount
  }
  REFUNDS {
    uuid id PK
    uuid payment_id FK
    bigint amount
    string status
    string provider_refund_id
  }
  HOST_PAYOUTS {
    uuid id PK
    uuid host_id
    bigint amount
    string idempotency_key UK
    string status
    int failure_count
  }
  DISPUTES {
    uuid id PK
    uuid booking_id UK
    uuid payment_id FK
    string status
    string resolution
    bigint refund_amount
  }
  STRIPE_WEBHOOK_EVENTS {
    uuid id PK
    string event_id UK
    string event_type
  }
  PAYMENTS ||--o{ ESCROW_LEDGER_ENTRIES : posts
  PAYMENTS ||--o{ REFUNDS : issues
  PAYMENTS ||--o| DISPUTES : frozen_by
```

### `reviews`, `messaging` & `analytics`

```mermaid
erDiagram
  REVIEWS {
    uuid id PK
    uuid booking_id
    uuid listing_id
    uuid reviewer_id
    uuid reviewee_id
    string direction
    string status
    int overall_rating
    datetime window_closes_at_utc
  }
  LISTING_RATING_AGGREGATES {
    uuid listing_id PK
    int review_count
    decimal avg_rating
    int stars_5_count
  }
  REVIEW_REPORTS {
    uuid id PK
    uuid review_id FK
    uuid reporter_id
    string reason
  }
  CONVERSATIONS {
    uuid id PK
    uuid listing_id
    uuid guest_id
    uuid host_id
    datetime last_message_at
    double response_time_minutes
  }
  MESSAGES {
    uuid id PK
    uuid conversation_id FK
    uuid sender_id
    string client_message_id
    string body
    bool was_masked
    datetime read_at
  }
  DAILY_BOOKINGS {
    uuid id PK
    date date
    uuid listing_id
    uuid host_id
    int confirmed_count
    int booked_nights
    bigint gross_revenue
  }
  LISTING_METRICS {
    uuid listing_id PK
    uuid host_id
    bool is_active
    int confirmed_bookings
    bigint gross_revenue
    bigint host_payout
  }
  BOOKING_PROJECTIONS {
    uuid booking_id PK
    uuid listing_id
    bool is_cancelled
    bool is_completed
    bool escrow_released_recorded
  }
  REVIEWS ||--o{ REVIEW_REPORTS : flagged_in
  CONVERSATIONS ||--o{ MESSAGES : contains
```
