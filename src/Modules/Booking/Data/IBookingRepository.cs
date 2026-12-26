using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Storage;
using StayFlow.Modules.Booking.Domain;

namespace StayFlow.Modules.Booking.Data;

public interface IBookingRepository
{
    Task<Domain.Booking?> FindByIdAsync(Guid bookingId, bool includeHistory = false, CancellationToken cancellationToken = default);

    Task<Domain.Booking?> FindPendingDuplicateByGuestAsync(
        Guid guestId,
        Guid listingId,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Domain.Booking> Items, int TotalCount)> GetGuestTripsAsync(
        Guid guestId,
        string? filter,
        DateOnly todayUtc,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<(IReadOnlyList<Domain.Booking> Items, int TotalCount)> GetHostReservationsAsync(
        Guid hostId,
        Guid? listingId,
        BookingStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Domain.Booking>> GetExpiredHoldsBatchAsync(
        DateTimeOffset utcNow,
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Domain.Booking>> GetConfirmedForCheckInScanAsync(
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Domain.Booking>> GetInStayForCheckOutScanAsync(
        int batchSize,
        CancellationToken cancellationToken = default);

    Task<IReadOnlyList<Domain.Booking>> GetFutureBookingsByHostAsync(
        Guid hostId,
        DateOnly todayUtc,
        CancellationToken cancellationToken = default);

    Task<CalendarEntry?> FindActiveCalendarEntryByBookingAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default);

    Task AddBookingAsync(Domain.Booking booking, CancellationToken cancellationToken = default);

    Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(CancellationToken cancellationToken = default);

    Task SaveChangesAsync(CancellationToken cancellationToken = default);
}

public sealed class BookingRepository(BookingDbContext db) : IBookingRepository
{
    public Task<Domain.Booking?> FindByIdAsync(
        Guid bookingId,
        bool includeHistory = false,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Domain.Booking> query = db.Bookings;
        if (includeHistory)
        {
            query = query.Include(b => b.StatusHistory);
        }

        return query.FirstOrDefaultAsync(b => b.Id == bookingId, cancellationToken);
    }

    public async Task<Domain.Booking?> FindPendingDuplicateByGuestAsync(
        Guid guestId,
        Guid listingId,
        DateOnly checkIn,
        DateOnly checkOut,
        CancellationToken cancellationToken = default)
    {
        var candidates = await db.Bookings
            .AsNoTracking()
            .Where(b => b.GuestId == guestId
                && b.ListingId == listingId
                && (b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Requested))
            .ToListAsync(cancellationToken);

        return candidates.FirstOrDefault(b => b.CheckIn < checkOut && checkIn < b.CheckOut);
    }

    public async Task<(IReadOnlyList<Domain.Booking> Items, int TotalCount)> GetGuestTripsAsync(
        Guid guestId,
        string? filter,
        DateOnly todayUtc,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Domain.Booking> query = db.Bookings
            .AsNoTracking()
            .Where(b => b.GuestId == guestId);

        query = filter?.Trim().ToLowerInvariant() switch
        {
            "upcoming" => query.Where(b =>
                (b.Status == BookingStatus.Confirmed || b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Requested)
                && b.CheckIn >= todayUtc),
            "current" => query.Where(b =>
                b.Status == BookingStatus.InStay
                || (b.Status == BookingStatus.Confirmed && b.CheckIn <= todayUtc && b.CheckOut > todayUtc)),
            "past" => query.Where(b =>
                b.Status == BookingStatus.Completed || b.Status == BookingStatus.Expired),
            "cancelled" => query.Where(b =>
                b.Status == BookingStatus.CancelledByGuest
                || b.Status == BookingStatus.CancelledByHost
                || b.Status == BookingStatus.Declined),
            _ => query
        };

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<(IReadOnlyList<Domain.Booking> Items, int TotalCount)> GetHostReservationsAsync(
        Guid hostId,
        Guid? listingId,
        BookingStatus? status,
        int page,
        int pageSize,
        CancellationToken cancellationToken = default)
    {
        IQueryable<Domain.Booking> query = db.Bookings
            .AsNoTracking()
            .Where(b => b.HostId == hostId);

        if (listingId.HasValue)
        {
            query = query.Where(b => b.ListingId == listingId.Value);
        }

        if (status.HasValue)
        {
            query = query.Where(b => b.Status == status.Value);
        }

        var total = await query.CountAsync(cancellationToken);
        var items = await query
            .OrderByDescending(b => b.CreatedAt)
            .Skip((page - 1) * pageSize)
            .Take(pageSize)
            .ToListAsync(cancellationToken);

        return (items, total);
    }

    public async Task<IReadOnlyList<Domain.Booking>> GetExpiredHoldsBatchAsync(
        DateTimeOffset utcNow,
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        return await db.Bookings
            .Where(b => (b.Status == BookingStatus.PendingPayment || b.Status == BookingStatus.Requested)
                && b.HoldExpiresAt != null
                && b.HoldExpiresAt <= utcNow)
            .OrderBy(b => b.HoldExpiresAt)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Domain.Booking>> GetConfirmedForCheckInScanAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        return await db.Bookings
            .Where(b => b.Status == BookingStatus.Confirmed)
            .OrderBy(b => b.CheckIn)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Domain.Booking>> GetInStayForCheckOutScanAsync(
        int batchSize,
        CancellationToken cancellationToken = default)
    {
        return await db.Bookings
            .Where(b => b.Status == BookingStatus.InStay)
            .OrderBy(b => b.CheckOut)
            .Take(batchSize)
            .ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Domain.Booking>> GetFutureBookingsByHostAsync(
        Guid hostId,
        DateOnly todayUtc,
        CancellationToken cancellationToken = default)
    {
        return await db.Bookings
            .Where(b => b.HostId == hostId
                && (b.Status == BookingStatus.Confirmed
                    || b.Status == BookingStatus.PendingPayment
                    || b.Status == BookingStatus.Requested)
                && b.CheckOut > todayUtc)
            .ToListAsync(cancellationToken);
    }

    public Task<CalendarEntry?> FindActiveCalendarEntryByBookingAsync(
        Guid bookingId,
        CancellationToken cancellationToken = default) =>
        db.CalendarEntries.FirstOrDefaultAsync(e => e.BookingId == bookingId && e.IsActive, cancellationToken);

    public Task AddBookingAsync(Domain.Booking booking, CancellationToken cancellationToken = default) =>
        db.Bookings.AddAsync(booking, cancellationToken).AsTask();

    public async Task<IDbContextTransaction?> BeginTransactionIfRelationalAsync(CancellationToken cancellationToken = default) =>
        db.Database.IsRelational()
            ? await db.Database.BeginTransactionAsync(cancellationToken)
            : null;

    public Task SaveChangesAsync(CancellationToken cancellationToken = default) =>
        db.SaveChangesAsync(cancellationToken);
}
