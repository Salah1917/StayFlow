using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Users.Domain;

namespace StayFlow.Modules.Users.Data;

public sealed class UsersDbContext : DbContext
{
    public UsersDbContext(DbContextOptions<UsersDbContext> options)
        : base(options)
    {
    }

    public DbSet<UserProfile> Profiles => Set<UserProfile>();

    public DbSet<UserProfileRole> ProfileRoles => Set<UserProfileRole>();

    public DbSet<HostProfile> HostProfiles => Set<HostProfile>();

    public DbSet<VerificationRequest> VerificationRequests => Set<VerificationRequest>();

    public DbSet<UserAuditLogEntry> AuditLogEntries => Set<UserAuditLogEntry>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        base.OnModelCreating(modelBuilder);
        modelBuilder.HasDefaultSchema("users");
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(UsersDbContext).Assembly);
    }
}
