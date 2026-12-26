using Microsoft.EntityFrameworkCore;
using Npgsql;
using StayFlow.Modules.Booking.Domain;

namespace StayFlow.Modules.Booking.Data;

public interface IBookingCalendarRepository
{
    Task<IReadOnlyList<CalendarEntry>> GetOverlappingActiveEntriesAsync(
        Guid listingId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default);

    Task<CalendarEntry?> FindBlockByIdAsync(
        Guid listingId,
        Guid blockId,
        CancellationToken cancellationToken = default);

    Task<bool> HasActiveFutureBookingsAsync(
        Guid listingId,
        DateOnly today,
        CancellationToken cancellationToken = default);

    Task<ListingPricing?> FindPricingAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task<ListingBookingSettings?> FindBookingSettingsAsync(Guid listingId, CancellationToken cancellationToken = default);

    Task AddCalendarEntryAsync(CalendarEntry entry, CancellationToken cancellationToken = default);

    Task AddPricingAsync(ListingPricing pricing, CancellationToken cancellationToken = default);

    Task AddBookingSettingsAsync(ListingBookingSettings settings, CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class BookingCalendarRepository(BookingDbContext db) : IBookingCalendarRepository
{
    public async Task<IReadOnlyList<CalendarEntry>> GetOverlappingActiveEntriesAsync(
        Guid listingId,
        DateOnly from,
        DateOnly to,
        CancellationToken cancellationToken = default)
    {
        var queryRange = CalendarEntry.CreateRange(from, to);

        if (db.Database.IsNpgsql())
        {
            return await db.CalendarEntries
                .AsNoTracking()
                .Where(e => e.ListingId == listingId && e.IsActive && e.StayRange.Overlaps(queryRange))
                .ToListAsync(cancellationToken);
        }

        // In-memory fallback for pure unit tests
        var all = await db.CalendarEntries
            .AsNoTracking()
            .Where(e => e.ListingId == listingId && e.IsActive)
            .ToListAsync(cancellationToken);

        return all.Where(e => e.Overlaps(from, to)).ToList();
    }

    public Task<CalendarEntry?> FindBlockByIdAsync(
        Guid listingId,
        Guid blockId,
        CancellationToken cancellationToken = default) =>
        db.CalendarEntries.FirstOrDefaultAsync(
            e => e.ListingId == listingId && e.Id == blockId && e.Kind == CalendarEntryKind.HostBlock && e.IsActive,
            cancellationToken);

    public async Task<bool> HasActiveFutureBookingsAsync(
        Guid listingId,
        DateOnly today,
        CancellationToken cancellationToken = default)
    {
        var entries = await db.CalendarEntries
            .AsNoTracking()
            .Where(e => e.ListingId == listingId && e.IsActive && e.Kind == CalendarEntryKind.GuestBooking)
            .ToListAsync(cancellationToken);

        return entries.Any(e => e.CheckOut > today);
    }

    public Task<ListingPricing?> FindPricingAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        db.ListingPricings.FirstOrDefaultAsync(p => p.Id == listingId, cancellationToken);

    public Task<ListingBookingSettings?> FindBookingSettingsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        db.ListingBookingSettings.FirstOrDefaultAsync(s => s.Id == listingId, cancellationToken);

    public Task AddCalendarEntryAsync(CalendarEntry entry, CancellationToken cancellationToken = default) =>
        db.CalendarEntries.AddAsync(entry, cancellationToken).AsTask();

    public Task AddPricingAsync(ListingPricing pricing, CancellationToken cancellationToken = default) =>
        db.ListingPricings.AddAsync(pricing, cancellationToken).AsTask();

    public Task AddBookingSettingsAsync(ListingBookingSettings settings, CancellationToken cancellationToken = default) =>
        db.ListingBookingSettings.AddAsync(settings, cancellationToken).AsTask();

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);

    public static bool IsExclusionViolation(DbUpdateException ex) =>
        ex.InnerException is PostgresException pg && pg.SqlState == PostgresErrorCodes.ExclusionViolation;
}
