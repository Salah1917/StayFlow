using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Payments.Domain;

namespace StayFlow.Modules.Payments.Data.Configurations;

internal sealed class PaymentConfiguration : IEntityTypeConfiguration<Payment>
{
    public void Configure(EntityTypeBuilder<Payment> builder)
    {
        builder.ToTable("payments");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
        builder.HasIndex(x => x.BookingId).IsUnique().HasDatabaseName("ux_payments_booking_id");

        builder.Property(x => x.GuestId).HasColumnName("guest_id").IsRequired();
        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.GrossAmount).HasColumnName("gross_amount").IsRequired();
        builder.Property(x => x.HostShareAmount).HasColumnName("host_share_amount").IsRequired();
        builder.Property(x => x.PlatformFeeAmount).HasColumnName("platform_fee_amount").IsRequired();
        builder.Property(x => x.RefundedAmount).HasColumnName("refunded_amount").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasConversion(s => PaymentStateMachine.ToSnakeCase(s), raw => ParseStatus(raw))
            .HasMaxLength(32)
            .IsRequired();

        builder.Property(x => x.PaymentIntentId).HasColumnName("payment_intent_id").HasMaxLength(Payment.MaxPaymentIntentIdLength);
        builder.HasIndex(x => x.PaymentIntentId)
            .IsUnique()
            .HasFilter("[payment_intent_id] IS NOT NULL")
            .HasDatabaseName("ux_payments_payment_intent_id");

        builder.Property(x => x.ClientSecret).HasColumnName("client_secret").HasMaxLength(Payment.MaxClientSecretLength);
        builder.Property(x => x.ReleaseAt).HasColumnName("release_at");
        builder.Property(x => x.HeldAt).HasColumnName("held_at");
        builder.Property(x => x.ReleasedAt).HasColumnName("released_at");
        builder.Property(x => x.PaidOutAt).HasColumnName("paid_out_at");
        builder.Property(x => x.FailedAt).HasColumnName("failed_at");
        builder.Property(x => x.FailureReason).HasColumnName("failure_reason").HasMaxLength(Payment.MaxFailureReasonLength);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.UpdatedAt).HasColumnName("updated_at").IsRequired();

        builder.Property(x => x.RowVersion)
            .HasColumnName("row_version")
            .IsRowVersion();

        builder.HasIndex(x => new { x.HostId, x.Status }).HasDatabaseName("ix_payments_host_status");
        builder.HasIndex(x => new { x.Status, x.ReleaseAt }).HasDatabaseName("ix_payments_status_release_at");
    }

    private static PaymentStatus ParseStatus(string raw) => raw switch
    {
        "pending" => PaymentStatus.Pending,
        "held" => PaymentStatus.Held,
        "release_scheduled" => PaymentStatus.ReleaseScheduled,
        "released" => PaymentStatus.Released,
        "paid_out" => PaymentStatus.PaidOut,
        "on_hold" => PaymentStatus.OnHold,
        "partially_refunded" => PaymentStatus.PartiallyRefunded,
        "refunded" => PaymentStatus.Refunded,
        "failed" => PaymentStatus.Failed,
        _ => PaymentStatus.Pending
    };
}

internal sealed class EscrowLedgerEntryConfiguration : IEntityTypeConfiguration<EscrowLedgerEntry>
{
    public void Configure(EntityTypeBuilder<EscrowLedgerEntry> builder)
    {
        builder.ToTable("escrow_ledger_entries");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(x => x.PaymentId).HasColumnName("payment_id").IsRequired();
        builder.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.Account).HasColumnName("account").HasConversion<string>().HasMaxLength(40).IsRequired();
        builder.Property(x => x.EntryType).HasColumnName("entry_type").HasConversion<string>().HasMaxLength(50).IsRequired();
        builder.Property(x => x.SourceEventId).HasColumnName("source_event_id").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(300).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();

        // Blocks duplicate processing of the same event for the same payment and entry type
        builder.HasIndex(x => new { x.PaymentId, x.EntryType, x.SourceEventId })
            .IsUnique()
            .HasDatabaseName("ux_escrow_ledger_payment_type_source");

        builder.HasIndex(x => new { x.HostId, x.Account }).HasDatabaseName("ix_escrow_ledger_host_account");
    }
}

internal sealed class RefundConfiguration : IEntityTypeConfiguration<Refund>
{
    public void Configure(EntityTypeBuilder<Refund> builder)
    {
        builder.ToTable("refunds");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.PaymentId).HasColumnName("payment_id").IsRequired();
        builder.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.Reason).HasColumnName("reason").HasMaxLength(Refund.MaxReasonLength).IsRequired();
        builder.Property(x => x.ProviderRefundId).HasColumnName("provider_refund_id").HasMaxLength(Refund.MaxProviderRefundIdLength);
        builder.Property(x => x.Status).HasConversion<string>().HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.ConfirmedAt).HasColumnName("confirmed_at");

        builder.HasIndex(x => x.PaymentId).HasDatabaseName("ix_refunds_payment_id");
    }
}

internal sealed class HostPayoutConfiguration : IEntityTypeConfiguration<HostPayout>
{
    public void Configure(EntityTypeBuilder<HostPayout> builder)
    {
        builder.ToTable("host_payouts");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.Amount).HasColumnName("amount").IsRequired();
        builder.Property(x => x.Currency).HasColumnName("currency").HasMaxLength(3).IsRequired();
        builder.Property(x => x.PayoutMethodToken).HasColumnName("payout_method_token").HasMaxLength(256).IsRequired();
        builder.Property(x => x.IdempotencyKey).HasColumnName("idempotency_key").HasMaxLength(200).IsRequired();
        builder.HasIndex(x => x.IdempotencyKey).IsUnique().HasDatabaseName("ux_host_payouts_idempotency");
        builder.Property(x => x.ExternalTransferId).HasColumnName("external_transfer_id").HasMaxLength(200);
        builder.Property(x => x.Status).HasConversion<string>().HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.FailureCount).HasColumnName("failure_count").IsRequired();
        builder.Property(x => x.LastError).HasColumnName("last_error").HasMaxLength(500);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.CompletedAt).HasColumnName("completed_at");

        builder.HasIndex(x => x.HostId).HasDatabaseName("ix_host_payouts_host_id");
    }
}

internal sealed class DisputeConfiguration : IEntityTypeConfiguration<Dispute>
{
    public void Configure(EntityTypeBuilder<Dispute> builder)
    {
        builder.ToTable("disputes");
        builder.HasKey(x => x.Id);
        builder.Property(x => x.Id).HasColumnName("id").ValueGeneratedNever();
        builder.Property(x => x.BookingId).HasColumnName("booking_id").IsRequired();
        builder.HasIndex(x => x.BookingId).IsUnique().HasDatabaseName("ux_disputes_booking_id");
        builder.Property(x => x.PaymentId).HasColumnName("payment_id").IsRequired();
        builder.Property(x => x.GuestId).HasColumnName("guest_id").IsRequired();
        builder.Property(x => x.HostId).HasColumnName("host_id").IsRequired();
        builder.Property(x => x.Description).HasColumnName("description").HasMaxLength(Dispute.MaxDescriptionLength).IsRequired();
        builder.Property(x => x.PhotoUrlsJson).HasColumnName("photo_urls_json").IsRequired();
        builder.Property(x => x.Status).HasConversion<string>().HasColumnName("status").HasMaxLength(20).IsRequired();
        builder.Property(x => x.Resolution).HasConversion<string>().HasColumnName("resolution").HasMaxLength(30);
        builder.Property(x => x.RefundAmount).HasColumnName("refund_amount");
        builder.Property(x => x.ResolvedByAdminId).HasColumnName("resolved_by_admin_id");
        builder.Property(x => x.AdminNotes).HasColumnName("admin_notes").HasMaxLength(1000);
        builder.Property(x => x.CreatedAt).HasColumnName("created_at").IsRequired();
        builder.Property(x => x.ResolvedAt).HasColumnName("resolved_at");

        builder.HasIndex(x => x.Status).HasDatabaseName("ix_disputes_status");
    }
}

internal sealed class WebhookEventConfiguration : IEntityTypeConfiguration<WebhookEvent>
{
    public void Configure(EntityTypeBuilder<WebhookEvent> builder)
    {
        builder.ToTable("webhook_events");
        builder.HasKey(x => x.EventId);
        builder.Property(x => x.EventId).HasColumnName("event_id").HasMaxLength(200).IsRequired();
        builder.Property(x => x.Type).HasColumnName("type").HasMaxLength(100).IsRequired();
        builder.Property(x => x.ProcessedAt).HasColumnName("processed_at").IsRequired();

        builder.HasIndex(x => x.Type).HasDatabaseName("ix_webhook_events_type");
    }
}
