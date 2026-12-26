using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Api.Infrastructure.Persistence.Configurations;

internal sealed class OutboxMessageConfiguration : IEntityTypeConfiguration<OutboxMessage>
{
    public void Configure(EntityTypeBuilder<OutboxMessage> builder)
    {
        builder.ToTable("outbox_messages");

        builder.HasKey(x => x.Id);

        builder.Property(x => x.Id)
            .HasColumnName("id");

        builder.Property(x => x.EventType)
            .HasColumnName("event_type")
            .HasMaxLength(512)
            .IsRequired();

        builder.Property(x => x.Payload)
            .HasColumnName("payload")
            .IsRequired();

        builder.Property(x => x.CorrelationId)
            .HasColumnName("correlation_id")
            .HasMaxLength(128);

        builder.Property(x => x.TraceParent)
            .HasColumnName("trace_parent")
            .HasMaxLength(128);

        builder.Property(x => x.TraceState)
            .HasColumnName("trace_state")
            .HasMaxLength(512);

        builder.Property(x => x.Status)
            .HasColumnName("status")
            .HasMaxLength(32)
            .HasConversion(
                status => StatusToString(status),
                raw => StringToStatus(raw))
            .IsRequired();

        builder.Property(x => x.RetryCount)
            .HasColumnName("retry_count")
            .IsRequired();

        builder.Property(x => x.LastError)
            .HasColumnName("last_error")
            .HasMaxLength(2000);

        builder.Property(x => x.OccurredAt)
            .HasColumnName("occurred_at")
            .IsRequired();

        builder.Property(x => x.ProcessedAt)
            .HasColumnName("processed_at");

        builder.Property(x => x.DeadLetteredAt)
            .HasColumnName("dead_lettered_at");

        builder.Property(x => x.NextRetryAt)
            .HasColumnName("next_retry_at");

        builder.HasIndex(x => new { x.Status, x.NextRetryAt })
            .HasDatabaseName("ix_outbox_messages_status_next_retry");

        builder.HasIndex(x => x.DeadLetteredAt)
            .HasDatabaseName("ix_outbox_messages_dead_lettered_at");
    }

    private static string StatusToString(OutboxMessageStatus status) => status switch
    {
        OutboxMessageStatus.Pending => "pending",
        OutboxMessageStatus.Processed => "processed",
        OutboxMessageStatus.DeadLettered => "dead_lettered",
        _ => "pending"
    };

    private static OutboxMessageStatus StringToStatus(string raw) => raw switch
    {
        "pending" => OutboxMessageStatus.Pending,
        "processed" => OutboxMessageStatus.Processed,
        "dead_lettered" => OutboxMessageStatus.DeadLettered,
        _ => OutboxMessageStatus.Pending
    };
}
