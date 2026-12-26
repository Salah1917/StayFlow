using System.Text.Json;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.ChangeTracking;
using Microsoft.EntityFrameworkCore.Metadata.Builders;
using Microsoft.EntityFrameworkCore.Storage.ValueConversion;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data.Configurations;

public sealed class HostProfileConfiguration : IEntityTypeConfiguration<HostProfile>
{
    public void Configure(EntityTypeBuilder<HostProfile> builder)
    {
        builder.ToTable("host_profiles");
        builder.HasKey(profile => profile.Id);
        builder.Property(profile => profile.Id).HasColumnName("user_id").ValueGeneratedNever();
        builder.Ignore(profile => profile.UserId);
        builder.Ignore(profile => profile.HasPayoutMethod);

        builder.Property(profile => profile.About)
            .HasColumnName("about")
            .HasMaxLength(HostProfile.MaxAboutLength);

        var languagesConverter = new ValueConverter<List<string>, string>(
            v => JsonSerializer.Serialize(v, JsonSerializerOptions.Web),
            v => JsonSerializer.Deserialize<List<string>>(v, JsonSerializerOptions.Web) ?? new List<string>());

        var languagesComparer = new ValueComparer<List<string>>(
            (left, right) => (left ?? new List<string>()).SequenceEqual(right ?? new List<string>()),
            list => list.Aggregate(0, (hash, item) => HashCode.Combine(hash, item.GetHashCode(StringComparison.OrdinalIgnoreCase))),
            list => list.ToList());

        builder.Property(profile => profile.Languages)
            .HasColumnName("languages")
            .HasColumnType("nvarchar(max)")
            .HasConversion(languagesConverter, languagesComparer)
            .IsRequired();

        builder.Property(profile => profile.ResponseTimeHint)
            .HasColumnName("response_time_hint")
            .HasMaxLength(HostProfile.MaxResponseTimeHintLength);

        builder.Property(profile => profile.Work)
            .HasColumnName("work")
            .HasMaxLength(HostProfile.MaxWorkLength);

        builder.Property(profile => profile.Location)
            .HasColumnName("location")
            .HasMaxLength(HostProfile.MaxLocationLength);

        builder.Property(profile => profile.PayoutMethodToken)
            .HasColumnName("payout_method_token")
            .HasMaxLength(HostProfile.MaxPayoutTokenLength);

        builder.Property(profile => profile.PayoutMethodLabel)
            .HasColumnName("payout_method_label")
            .HasMaxLength(HostProfile.MaxPayoutLabelLength);

        builder.Property(profile => profile.PayoutMethodUpdatedAt)
            .HasColumnName("payout_method_updated_at");

        builder.Property(profile => profile.CreatedAt).HasColumnName("created_at");
        builder.Property(profile => profile.UpdatedAt).HasColumnName("updated_at");
    }
}
