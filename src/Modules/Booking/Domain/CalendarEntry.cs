using NpgsqlTypes;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public enum CalendarEntryKind
{
    GuestBooking,
    HostBlock
}

/// <summary>
/// Owns a half-open <c>[check_in, check_out)</c> date range for a listing.
/// Protected by PostgreSQL exclusion constraint <c>no_overlapping_entries</c>.
/// </summary>
public sealed class CalendarEntry : Entity<Guid>
{
    public const int MaxReasonLength = 250;

    private CalendarEntry()
    {
    }

    private CalendarEntry(
        Guid id,
        Guid listingId,
        NpgsqlRange<DateOnly> stayRange,
        CalendarEntryKind kind,
        Guid? bookingId,
        string? reason,
        DateTimeOffset createdAt)
        : base(id)
    {
        ListingId = listingId;
        StayRange = stayRange;
        Kind = kind;
        BookingId = bookingId;
        Reason = reason;
        IsActive = true;
        CreatedAt = createdAt;
    }

    public Guid ListingId { get; private set; }

    public NpgsqlRange<DateOnly> StayRange { get; private set; }

    public CalendarEntryKind Kind { get; private set; }

    public Guid? BookingId { get; private set; }

    public string? Reason { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public DateOnly CheckIn => StayRange.LowerBound;

    public DateOnly CheckOut => StayRange.UpperBound;

    public static NpgsqlRange<DateOnly> CreateRange(DateOnly from, DateOnly to)
    {
        if (from >= to)
        {
            throw new DomainException("Start date (from) must be strictly before end date (to).");
        }

        return new NpgsqlRange<DateOnly>(
            from,
            lowerBoundIsInclusive: true,
            lowerBoundInfinite: false,
            to,
            upperBoundIsInclusive: false,
            upperBoundInfinite: false);
    }

    public static CalendarEntry CreateHostBlock(
        Guid listingId,
        DateOnly from,
        DateOnly to,
        string? reason,
        DateTimeOffset now)
    {
        if (listingId == Guid.Empty)
        {
            throw new DomainException("Listing ID is required.");
        }

        var trimmedReason = string.IsNullOrWhiteSpace(reason) ? null : reason.Trim();
        if (trimmedReason is { Length: > MaxReasonLength })
        {
            throw new DomainException($"Reason cannot exceed {MaxReasonLength} characters.");
        }

        return new CalendarEntry(
            Guid.NewGuid(),
            listingId,
            CreateRange(from, to),
            CalendarEntryKind.HostBlock,
            bookingId: null,
            trimmedReason,
            now);
    }

    public static CalendarEntry CreateGuestBooking(
        Guid listingId,
        Guid bookingId,
        DateOnly checkIn,
        DateOnly checkOut,
        DateTimeOffset now)
    {
        if (listingId == Guid.Empty)
        {
            throw new DomainException("Listing ID is required.");
        }
        if (bookingId == Guid.Empty)
        {
            throw new DomainException("Booking ID is required.");
        }

        return new CalendarEntry(
            Guid.NewGuid(),
            listingId,
            CreateRange(checkIn, checkOut),
            CalendarEntryKind.GuestBooking,
            bookingId,
            reason: null,
            now);
    }

    public bool Overlaps(DateOnly from, DateOnly to) =>
        IsActive && CheckIn < to && from < CheckOut;

    public void Deactivate()
    {
        IsActive = false;
    }
}
