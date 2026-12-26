using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data.Configurations;

public sealed class UserAuditLogEntryConfiguration : IEntityTypeConfiguration<UserAuditLogEntry>
{
    public void Configure(EntityTypeBuilder<UserAuditLogEntry> builder)
    {
        builder.ToTable("audit_log_entries");
        builder.HasKey(entry => entry.Id);
        builder.Property(entry => entry.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(entry => entry.AdminUserId).HasColumnName("admin_user_id");
        builder.Property(entry => entry.TargetUserId).HasColumnName("target_user_id");
        builder.HasIndex(entry => entry.TargetUserId);

        builder.Property(entry => entry.Action)
            .HasColumnName("action")
            .HasConversion<string>()
            .HasMaxLength(40)
            .IsRequired();

        builder.Property(entry => entry.PreviousStatus)
            .HasColumnName("previous_status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(entry => entry.NewStatus)
            .HasColumnName("new_status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(entry => entry.Reason)
            .HasColumnName("reason")
            .HasMaxLength(UserAuditLogEntry.MaxReasonLength);

        builder.Property(entry => entry.CreatedAt).HasColumnName("created_at");
    }
}
