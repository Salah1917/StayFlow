using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data.Configurations;

public sealed class UserProfileRoleConfiguration : IEntityTypeConfiguration<UserProfileRole>
{
    public void Configure(EntityTypeBuilder<UserProfileRole> builder)
    {
        builder.ToTable("user_roles");
        builder.HasKey(role => new { role.UserId, role.Role });
        builder.Property(role => role.UserId).HasColumnName("user_id");
        builder.Property(role => role.Role)
            .HasColumnName("role")
            .HasMaxLength(20)
            .IsRequired();
        builder.HasIndex(role => role.Role);
    }
}
