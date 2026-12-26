using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data.Configurations;

public sealed class VerificationRequestConfiguration : IEntityTypeConfiguration<VerificationRequest>
{
    public void Configure(EntityTypeBuilder<VerificationRequest> builder)
    {
        builder.ToTable("verification_requests");
        builder.HasKey(v => v.Id);
        builder.Property(v => v.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(v => v.UserId).HasColumnName("user_id").IsRequired();
        builder.HasIndex(v => v.UserId);

        builder.Property(v => v.DocumentType)
            .HasColumnName("document_type")
            .HasMaxLength(VerificationRequest.MaxDocumentTypeLength)
            .IsRequired();

        builder.Property(v => v.ReferenceCode)
            .HasColumnName("reference_code")
            .HasMaxLength(VerificationRequest.MaxReferenceCodeLength)
            .IsRequired();

        builder.Property(v => v.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(v => v.ReviewedByAdminId).HasColumnName("reviewed_by_admin_id");

        builder.Property(v => v.RejectionReason)
            .HasColumnName("rejection_reason")
            .HasMaxLength(VerificationRequest.MaxReasonLength);

        builder.Property(v => v.CreatedAt).HasColumnName("created_at");
        builder.Property(v => v.ReviewedAt).HasColumnName("reviewed_at");
    }
}
