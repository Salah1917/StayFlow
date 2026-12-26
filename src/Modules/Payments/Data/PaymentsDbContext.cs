using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Payments.Domain;

namespace StayFlow.Modules.Payments.Data;

public sealed class PaymentsDbContext : DbContext
{
    public const string SchemaName = "payments";

    public PaymentsDbContext(DbContextOptions<PaymentsDbContext> options) : base(options)
    {
    }

    public DbSet<Payment> Payments => Set<Payment>();
    public DbSet<EscrowLedgerEntry> LedgerEntries => Set<EscrowLedgerEntry>();
    public DbSet<Refund> Refunds => Set<Refund>();
    public DbSet<HostPayout> HostPayouts => Set<HostPayout>();
    public DbSet<Dispute> Disputes => Set<Dispute>();
    public DbSet<WebhookEvent> WebhookEvents => Set<WebhookEvent>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(PaymentsDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
