using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data.Configurations;

public sealed class UserProfileConfiguration : IEntityTypeConfiguration<UserProfile>
{
    public void Configure(EntityTypeBuilder<UserProfile> builder)
    {
        builder.ToTable("profiles");
        builder.HasKey(profile => profile.Id);
        builder.Property(profile => profile.Id).HasColumnName("id").ValueGeneratedNever();

        builder.Property(profile => profile.Email)
            .HasColumnName("email")
            .HasMaxLength(320)
            .IsRequired();
        builder.HasIndex(profile => profile.Email).IsUnique();

        builder.Property(profile => profile.FullName)
            .HasColumnName("full_name")
            .HasMaxLength(200)
            .IsRequired();
        builder.Property(profile => profile.Phone)
            .HasColumnName("phone")
            .HasMaxLength(32);
        builder.Property(profile => profile.AvatarUrl)
            .HasColumnName("avatar_url")
            .HasMaxLength(2048);
        builder.Property(profile => profile.Bio)
            .HasColumnName("bio")
            .HasMaxLength(1000);
        builder.Property(profile => profile.IsVerified)
            .HasColumnName("is_verified")
            .IsRequired()
            .HasDefaultValue(false);

        builder.Property(profile => profile.Status)
            .HasColumnName("status")
            .HasConversion<string>()
            .HasMaxLength(20)
            .IsRequired();

        builder.Property(profile => profile.CreatedAt).HasColumnName("created_at");
        builder.Property(profile => profile.UpdatedAt).HasColumnName("updated_at");

        builder.Ignore(profile => profile.FirstName);

        builder.HasMany(profile => profile.Roles)
            .WithOne(role => role.User)
            .HasForeignKey(role => role.UserId)
            .OnDelete(DeleteBehavior.Cascade);
    }
}
