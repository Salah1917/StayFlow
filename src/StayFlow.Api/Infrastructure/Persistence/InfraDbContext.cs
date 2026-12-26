using Microsoft.EntityFrameworkCore;
using StayFlow.SharedKernel.Idempotency;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Api.Infrastructure.Persistence;

/// <summary>
/// Cross-cutting host infrastructure database context (PostgreSQL, <c>infra</c> schema)
/// storing transactional outbox messages and idempotency records.
/// </summary>
public sealed class InfraDbContext : DbContext
{
    public const string SchemaName = "infra";

    public InfraDbContext(DbContextOptions<InfraDbContext> options)
        : base(options)
    {
    }

    public DbSet<OutboxMessage> OutboxMessages => Set<OutboxMessage>();

    public DbSet<IdempotencyRecord> IdempotencyRecords => Set<IdempotencyRecord>();

    protected override void OnModelCreating(ModelBuilder modelBuilder)
    {
        modelBuilder.HasDefaultSchema(SchemaName);
        modelBuilder.ApplyConfigurationsFromAssembly(typeof(InfraDbContext).Assembly);
        base.OnModelCreating(modelBuilder);
    }
}
