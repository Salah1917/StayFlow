using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Payments.Domain;
using StayFlow.Modules.Payments.Services;

namespace StayFlow.Modules.Payments.Data;

public interface IPaymentsRepository
{
    Task<Payment?> FindByIdAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<Payment?> FindByBookingIdAsync(Guid bookingId, CancellationToken cancellationToken = default);
    Task<Payment?> FindByPaymentIntentIdAsync(string paymentIntentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Payment>> GetDueEscrowReleasesAsync(DateTimeOffset utcNow, int batchSize, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Payment>> GetReleasedPaymentsForHostAsync(Guid hostId, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<Payment> Items, int TotalCount)> GetHostPaymentsAsync(Guid hostId, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<IReadOnlyList<EscrowLedgerEntry>> GetLedgerEntriesForPaymentAsync(Guid paymentId, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<EscrowLedgerEntry>> GetLedgerEntriesForHostAsync(Guid hostId, DateTimeOffset? from, DateTimeOffset? to, CancellationToken cancellationToken = default);
    Task<IReadOnlyList<Guid>> GetHostIdsWithAvailableBalanceAsync(CancellationToken cancellationToken = default);
    Task<bool> LedgerEntryExistsAsync(Guid paymentId, LedgerEntryType entryType, string sourceEventId, CancellationToken cancellationToken = default);

    Task<Dispute?> FindDisputeByIdAsync(Guid disputeId, CancellationToken cancellationToken = default);
    Task<Dispute?> FindDisputeByBookingIdAsync(Guid bookingId, CancellationToken cancellationToken = default);
    Task<bool> HasOpenDisputeForBookingAsync(Guid bookingId, CancellationToken cancellationToken = default);
    Task<(IReadOnlyList<Dispute> Items, int TotalCount)> GetDisputesAsync(string? status, int page, int pageSize, CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<HostPayout> Items, int TotalCount)> GetHostPayoutsAsync(Guid hostId, int page, int pageSize, CancellationToken cancellationToken = default);
    Task<HostPayout?> FindLatestFailedPayoutForHostAsync(Guid hostId, CancellationToken cancellationToken = default);

    Task AddPaymentAsync(Payment payment, CancellationToken cancellationToken = default);
    Task AddLedgerEntriesAsync(IEnumerable<EscrowLedgerEntry> entries, CancellationToken cancellationToken = default);
    Task AddRefundAsync(Refund refund, CancellationToken cancellationToken = default);
    Task AddDisputeAsync(Dispute dispute, CancellationToken cancellationToken = default);
    Task AddPayoutAsync(HostPayout payout, CancellationToken cancellationToken = default);
    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class PaymentsRepository(PaymentsDbContext db) : IPaymentsRepository
{
    public Task<Payment?> FindByIdAsync(Guid paymentId, CancellationToken cancellationToken = default) =>
        db.Payments.FirstOrDefaultAsync(p => p.Id == paymentId, cancellationToken);

    public Task<Payment?> FindByBookingIdAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
        db.Payments.FirstOrDefaultAsync(p => p.BookingId == bookingId, cancellationToken);

    public Task<Payment?> FindByPaymentIntentIdAsync(string paymentIntentId, CancellationToken cancellationToken = default) =>
        db.Payments.FirstOrDefaultAsync(p => p.PaymentIntentId == paymentIntentId, cancellationToken);

    public async Task<IReadOnlyList<Payment>> GetDueEscrowReleasesAsync(
        DateTimeOffset utcNow,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        var openDisputeBookingIds = db.Disputes
            .AsNoTracking()
            .Where(d => d.Status == DisputeStatus.Open)
            .Select(d => d.BookingId);

        return await db.Payments
            .Where(p => p.Status == PaymentStatus.ReleaseScheduled
                && p.ReleaseAt != null
                && p.ReleaseAt <= utcNow
                && !openDisputeBookingIds.Contains(p.BookingId))
            .OrderBy(p => p.ReleaseAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Payment>> GetReleasedPaymentsForHostAsync(
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        return await db.Payments
            .Where(p => p.HostId == hostId && (p.Status == PaymentStatus.Released || p.Status == PaymentStatus.PartiallyRefunded))
            .OrderBy(p => p.CreatedAt)
            .ToListAsync(cancellationToken);
    }

    public async Task<(IReadOnlyList<Payment> Items, int TotalCount)> GetHostPaymentsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.Payments.AsNoTracking().Where(p => p.HostId == hostId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<IReadOnlyList<EscrowLedgerEntry>> GetLedgerEntriesForPaymentAsync(
        Guid paymentId,
        CancellationToken cancellationToken = default) =>
        await db.LedgerEntries.AsNoTracking().Where(e => e.PaymentId == paymentId).ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<EscrowLedgerEntry>> GetLedgerEntriesForHostAsync(
        Guid hostId,
        DateTimeOffset? from,
        DateTimeOffset? to,
        CancellationToken cancellationToken = default)
    {
        var query = db.LedgerEntries.AsNoTracking().Where(e => e.HostId == hostId);
        if (from.HasValue)
        {
            query = query.Where(e => e.CreatedAt >= from.Value);
        }
        if (to.HasValue)
        {
            query = query.Where(e => e.CreatedAt <= to.Value);
        }

        return await query.ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Guid>> GetHostIdsWithAvailableBalanceAsync(CancellationToken cancellationToken = default)
    {
        var entries = await db.LedgerEntries
            .AsNoTracking()
            .Where(e => e.Account == LedgerAccount.HostPayableAvailable)
            .GroupBy(e => e.HostId)
            .Select(g => new { HostId = g.Key, Balance = -g.Sum(x => x.Amount) })
            .Where(x => x.Balance > 0)
            .ToListAsync(cancellationToken);

        return entries.Select(x => x.HostId).ToArray();
    }

    public Task<bool> LedgerEntryExistsAsync(
        Guid paymentId,
        LedgerEntryType entryType,
        string sourceEventId,
        CancellationToken cancellationToken = default) =>
        db.LedgerEntries.AsNoTracking().AnyAsync(
            e => e.PaymentId == paymentId && e.EntryType == entryType && e.SourceEventId == sourceEventId,
            cancellationToken);

    public Task<Dispute?> FindDisputeByIdAsync(Guid disputeId, CancellationToken cancellationToken = default) =>
        db.Disputes.FirstOrDefaultAsync(d => d.Id == disputeId, cancellationToken);

    public Task<Dispute?> FindDisputeByBookingIdAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
        db.Disputes.FirstOrDefaultAsync(d => d.BookingId == bookingId, cancellationToken);

    public Task<bool> HasOpenDisputeForBookingAsync(Guid bookingId, CancellationToken cancellationToken = default) =>
        db.Disputes.AsNoTracking().AnyAsync(d => d.BookingId == bookingId && d.Status == DisputeStatus.Open, cancellationToken);

    public async Task<(IReadOnlyList<Dispute> Items, int TotalCount)> GetDisputesAsync(
        string? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Dispute> query = db.Disputes.AsNoTracking();
        if (!string.IsNullOrWhiteSpace(status) && Enum.TryParse<DisputeStatus>(status, ignoreCase: true, out var parsed))
        {
            query = query.Where(d => d.Status == parsed);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(d => d.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public async Task<(IReadOnlyList<HostPayout> Items, int TotalCount)> GetHostPayoutsAsync(
        Guid hostId,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        var query = db.HostPayouts.AsNoTracking().Where(p => p.HostId == hostId);
        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(p => p.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);
        return (items, total);
    }

    public Task<HostPayout?> FindLatestFailedPayoutForHostAsync(Guid hostId, CancellationToken cancellationToken = default) =>
        db.HostPayouts
            .Where(p => p.HostId == hostId && p.Status == PayoutStatus.Failed)
            .OrderByDescending(p => p.CreatedAt)
            .FirstOrDefaultAsync(cancellationToken);

    public Task AddPaymentAsync(Payment payment, CancellationToken cancellationToken = default) =>
        db.Payments.AddAsync(payment, cancellationToken).AsTask();

    public Task AddLedgerEntriesAsync(IEnumerable<EscrowLedgerEntry> entries, CancellationToken cancellationToken = default) =>
        db.LedgerEntries.AddRangeAsync(entries, cancellationToken);

    public Task AddRefundAsync(Refund refund, CancellationToken cancellationToken = default) =>
        db.Refunds.AddAsync(refund, cancellationToken).AsTask();

    public Task AddDisputeAsync(Dispute dispute, CancellationToken cancellationToken = default) =>
        db.Disputes.AddAsync(dispute, cancellationToken).AsTask();

    public Task AddPayoutAsync(HostPayout payout, CancellationToken cancellationToken = default) =>
        db.HostPayouts.AddAsync(payout, cancellationToken).AsTask();

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}

public sealed class DbWebhookEventStore(PaymentsDbContext db) : IWebhookEventStore
{
    public Task<bool> IsProcessedAsync(string eventId, CancellationToken cancellationToken = default) =>
        db.WebhookEvents.AsNoTracking().AnyAsync(e => e.EventId == eventId, cancellationToken);

    public async Task MarkProcessedAsync(string eventId, string type, CancellationToken cancellationToken = default)
    {
        if (await IsProcessedAsync(eventId, cancellationToken))
        {
            return;
        }

        await db.WebhookEvents.AddAsync(new WebhookEvent
        {
            EventId = eventId,
            Type = type,
            ProcessedAt = DateTimeOffset.UtcNow
        }, cancellationToken);
        await db.SaveChangesAsync(cancellationToken);
    }
}
