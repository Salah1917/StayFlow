# Database Schemas — StayFlow Modular Monolith

StayFlow enforces a strict **one-schema-per-module** rule across two database engines:
- **PostgreSQL 16 + PostGIS (`postgis/postgis:16-3.4`)**: `infra`, `listings`, `booking`, `search`
- **SQL Server**: `auth`, `users`, `media`, `notifications`, `payments`, `reviews`, `messaging`, `analytics`

Conventions: `Guid` primary keys (`ValueGeneratedNever()`), `snake_case` tables/columns, UTC `DateTimeOffset` timestamps, `DateOnly`/`TimeOnly` stay dates, `long` integer minor units for money, and per-schema `__EFMigrationsHistory`.

---

## 1. PostgreSQL Schemas

### `infra` (`InfraDbContext` — `StayFlow.Api`)

| Table | Key Columns & Constraints |
|---|---|
| `outbox_messages` | `id` PK, `event_type`, `payload`, `correlation_id?`, `trace_parent?`, `trace_state?`, `status` (`pending`/`processed`/`dead_lettered`), `retry_count`, `last_error?`, `occurred_at`, `processed_at?`, `dead_lettered_at?`, `next_retry_at?`; indexes `(status, next_retry_at)`, `(dead_lettered_at)` |
| `idempotency_records` | `id` PK, `user_id`, `key`, `method`, `path`, `request_hash`, `status_code`, `content_type`, `response_body`, `created_at`, `expires_at`; unique `(user_id, key)`, index `(expires_at)` |

### `listings` (`ListingsDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `listings` | `id` PK, `host_id`, `title`, `slug` (UK `ux_listings_slug`), `description`, `property_type`, `room_type`, `max_guests`, `bedrooms`, `beds`, `bathrooms`, `address_*` (owned), `location` (`geography(Point, 4326)` + GIST `ix_listings_location_gist`), `time_zone`, `rule_*` (owned), `cancellation_policy`, `status` (`Draft`/`Published`/`Unpublished`), `unpublished_reason?`, `deleted_at?` (soft-delete global filter), timestamps; index `(host_id, status)` |
| `amenities` | `id` PK (`int`, 20 seeded), `name`, `slug` (UK), `category` (`Basics`/`Safety`/`Kitchen`/`Outdoor`) |
| `listing_amenities` | Composite PK `(listing_id, amenity_id)`, FKs to `listings` & `amenities` |
| `wishlist_items` | `id` PK, `user_id`, `listing_id`, `created_at`; unique `(user_id, listing_id)` |

### `booking` (`BookingDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `calendar_entries` | `id` PK, `listing_id`, `stay_range` (`daterange` `[)`), `kind` (`guest_booking`/`host_block`), `booking_id?`, `reason?`, `is_active`, `created_at`; **GIST exclusion constraint** `no_overlapping_entries` (`EXCLUDE USING gist (listing_id WITH =, stay_range WITH &&) WHERE (is_active)`) |
| `listing_pricings` | `listing_id` PK, `base_price`, `weekend_price?`, `currency`, `cleaning_fee`, `weekly_discount_percent`, `monthly_discount_percent`, `seasonal_rules` (`jsonb`), `date_overrides` (`jsonb`), early-bird/last-minute/occupancy-surge columns, timestamps |
| `listing_booking_settings` | `listing_id` PK, `min_nights`, `max_nights`, `advance_notice_days`, `booking_window_days`, `check_in_time`, `check_out_time`, `instant_book`, timestamps |
| `bookings` | `id` PK, `listing_id`, `guest_id`, `host_id`, `check_in`, `check_out`, `adults`, `children`, `infants`, `message_to_host?`, `status`, `confirmation_code` (UK), `currency`, `accommodation_subtotal`, `net_accommodation`, `first_night_price`, `cleaning_fee`, `guest_service_fee`, `host_service_fee`, `total_amount`, `nightly_breakdown_json` (`jsonb`), policy snapshot fields, `listing_time_zone`, `check_in_time`, `check_out_time`, `hold_expires_at?`, `confirmed_at?`, `checked_in_at?`, `completed_at?`, `cancelled_at?`, `cancelled_by?`, `cancellation_reason?`, `refund_amount?`, `host_penalty_recorded`, `xmin` (`xid` concurrency token), timestamps; indexes `(guest_id, status)`, `(host_id, status)`, `(status, hold_expires_at)` |
| `booking_status_history` | `id` PK, `booking_id` FK, `from_status`, `to_status`, `reason?`, `actor`, `occurred_at` |

### `search` (`SearchDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `listing_index` | `listing_id` PK, `title`, `slug`, `location` (`geography(Point, 4326)` + GIST `ix_listing_index_location_gist`), `property_type`, `room_type`, `max_guests`, `bedrooms`, `base_price` (B-tree), `currency`, `avg_rating` (B-tree), `rating_count`, `amenity_ids` (`integer[]` + GIN `ix_listing_index_amenities_gin`), `cover_photo_url?`, `instant_book`, `updated_at` |
| `places` | `id` PK (`int`, 10 seeded cities), `name` (index), `country_code`, `lat`, `lng`, `sw_lat`, `sw_lng`, `ne_lat`, `ne_lng` |

---

## 2. SQL Server Schemas

### `auth` (`AuthDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `users` | `id` PK, `email` (UK), `password_hash`, `full_name`, `status`, `failed_login_attempts`, `lockout_until?`, `created_at`, `updated_at`, `last_login_at?` |
| `user_roles` | Composite PK `(user_id, role)` |
| `otp_codes` | `id` PK, `user_id` FK, `code_hash`, `purpose`, `attempt_count`, `consumed_at?`, `expires_at` |
| `refresh_tokens` | `id` PK, `user_id` FK, `family_id`, `token_hash` (UK), `revoked_at?`, `revoked_reason?`, `replaced_by_token_id?`, `expires_at` |
| `password_reset_tokens` | `id` PK, `user_id` FK, `token_hash` (UK), `used_at?`, `expires_at` |
| `login_attempts` | `id` PK, `user_id?`, `email`, `ip_address`, `user_agent?`, `outcome`, `attempted_at` |

### `users` (`UsersDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `profiles` | `id` PK, `email` (UK), `full_name`, `phone?`, `avatar_url?`, `bio?`, `is_verified`, `status`, timestamps |
| `user_roles` | Composite PK `(user_id, role)` |
| `host_profiles` | `user_id` PK, `about?`, `languages` (`nvarchar(max)` JSON), `response_time_hint?`, `work?`, `location?`, `payout_method_token?`, `payout_method_label?`, `payout_method_updated_at?`, timestamps |
| `verification_requests` | `id` PK, `user_id`, `document_type`, `reference_code`, `status`, `reviewed_by_admin_id?`, `decision_reason?`, timestamps |
| `user_audit_logs` | `id` PK, `user_id`, `actor_id`, `action`, `details?`, `created_at` |

### `media` (`MediaDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `images` | `id` PK, `owner_id`, `kind`, `original_file_name`, `content_type`, `size_bytes`, `original_object_key`, `created_at` |
| `image_variants` | `id` PK, `image_asset_id` FK, `label` (`thumbnail`/`medium`/`large`), `width`, `height`, `object_key`; unique `(image_asset_id, label)` |
| `listing_photos` | `id` PK, `listing_id`, `host_id`, `image_asset_id` FK (UK), `sort_order`, `caption?`, timestamps; index `(listing_id, sort_order)` |

### `notifications` (`NotificationDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `Notifications` | `id` PK, `user_id`, `channel`, `type`, `recipient_email`, `subject`, `body`, `template_name`, `metadata?`, `status`, `retry_count`, `next_retry_at?`, `sent_at?`, `read_at?`, timestamps |
| `NotificationPreferences` | `id` PK, `user_id` (UK), `email_enabled`, `promotional_emails_enabled`, `language`, timestamps |

### `payments` (`PaymentsDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `payments` | `id` PK, `booking_id` (UK), `guest_id`, `host_id`, `gross_amount`, `host_share_amount`, `platform_fee_amount`, `refunded_amount`, `currency`, `status`, `payment_intent_id?` (filtered UK), `client_secret?`, `release_at?`, `held_at?`, `released_at?`, `paid_out_at?`, `failed_at?`, `failure_reason?`, `row_version` (`rowversion`), timestamps; indexes `(host_id, status)`, `(status, release_at)` |
| `escrow_ledger_entries` | `id` PK, `payment_id`, `booking_id`, `host_id`, `account`, `entry_type`, `source_event_id`, `amount`, `currency`, `description`, `created_at`; **unique `(payment_id, entry_type, source_event_id)`**, index `(host_id, account)` |
| `refunds` | `id` PK, `payment_id`, `booking_id`, `amount`, `currency`, `reason`, `provider_refund_id?`, `status`, `created_at`, `confirmed_at?` |
| `host_payouts` | `id` PK, `host_id`, `amount`, `currency`, `payout_method_token`, `idempotency_key` (UK), `external_transfer_id?`, `status`, `failure_count`, `last_error?`, `created_at`, `completed_at?` |
| `disputes` | `id` PK, `booking_id` (UK), `payment_id`, `guest_id`, `host_id`, `description`, `photo_urls_json`, `status`, `resolution?`, `refund_amount?`, `resolved_by_admin_id?`, `resolution_notes?`, timestamps |
| `stripe_webhook_events` | `id` PK, `event_id` (UK), `event_type`, `processed_at` |

### `reviews` (`ReviewsDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `reviews` | `id` PK, `booking_id`, `listing_id`, `reviewer_id`, `reviewee_id`, `direction` (`GuestToListing`/`HostToGuest`), `status` (`Submitted`/`Published`/`Hidden`), `overall_rating`, 6 category ratings (`cleanliness`..`value`), `comment`, `private_feedback?`, `host_response?`, `host_responded_at?`, `completed_at_utc`, `window_closes_at_utc`, `submitted_at`, `published_at?`, moderation fields; **unique `(booking_id, reviewer_id)`**, indexes `(listing_id, status)`, `(status, window_closes_at_utc)` |
| `listing_rating_aggregates` | `listing_id` PK, `review_count`, `avg_rating`, `avg_cleanliness`..`avg_value`, `stars_1_count`..`stars_5_count`, `updated_at` |
| `review_reports` | `id` PK, `review_id`, `reporter_id`, `reason`, `created_at` |

### `messaging` (`MessagingDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `conversations` | `id` PK, `listing_id`, `guest_id`, `host_id`, `created_at`, `last_message_at?`, `last_message_preview?`, `first_guest_message_at?`, `first_host_reply_at?`, `response_time_minutes?`; **unique `(guest_id, host_id, listing_id)`**, index `(host_id)` |
| `messages` | `id` PK, `conversation_id`, `sender_id`, `client_message_id?`, `body`, `was_masked`, `read_at?`, `created_at`; index `(conversation_id, created_at, id)`, **filtered unique `(conversation_id, client_message_id)`** |

### `analytics` (`AnalyticsDbContext`)

| Table | Key Columns & Constraints |
|---|---|
| `daily_bookings` | `id` PK, `date`, `listing_id`, `host_id`, `city`, `confirmed_count`, `cancelled_count`, `completed_count`, `booked_nights`, `gross_revenue`, `host_payout`, `refunds_amount`, `currency`, `updated_at`; **unique `(date, listing_id)`**, index `(host_id, date)` |
| `listing_metrics` | `listing_id` PK, `host_id`, `title`, `city`, `is_active`, `confirmed_bookings`, `cancelled_bookings`, `completed_bookings`, `booked_nights`, `gross_revenue`, `host_payout`, `refunds_amount`, `currency`, `updated_at`; indexes `(host_id)`, `(is_active)` |
| `booking_projections` | `booking_id` PK, `listing_id`, `host_id`, `city`, `check_in`, `check_out`, `gross_amount`, `currency`, `is_cancelled`, `is_completed`, `escrow_released_recorded`, `confirmed_at` |
