using System.Globalization;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed class ListingBookingSettings : Entity<Guid>
{
    private ListingBookingSettings()
    {
    }

    private ListingBookingSettings(Guid listingId, DateTimeOffset now)
        : base(listingId)
    {
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ListingId => Id;

    public int MinNights { get; private set; } = 1;

    public int MaxNights { get; private set; } = 365;

    public int AdvanceNoticeDays { get; private set; } = 0;

    public int BookingWindowDays { get; private set; } = 365;

    public TimeOnly CheckInTime { get; private set; } = new(15, 0);

    public TimeOnly CheckOutTime { get; private set; } = new(11, 0);

    public bool InstantBook { get; private set; } = true;

    public DateTimeOffset CreatedAt { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public static ListingBookingSettings CreateOrUpdate(
        ListingBookingSettings? existing,
        Guid listingId,
        int minNights,
        int maxNights,
        int advanceNoticeDays,
        int bookingWindowDays,
        string checkInTime,
        string checkOutTime,
        bool instantBook,
        DateTimeOffset now)
    {
        if (minNights < 1 || minNights > 365)
        {
            throw new DomainException("min_nights must be between 1 and 365.");
        }

        if (maxNights < 1 || maxNights > 365)
        {
            throw new DomainException("max_nights must be between 1 and 365.");
        }

        if (minNights > maxNights)
        {
            throw new DomainException("min_nights cannot be greater than max_nights.");
        }

        if (advanceNoticeDays is < 0 or > 90)
        {
            throw new DomainException("advance_notice_days must be between 0 and 90.");
        }

        if (bookingWindowDays is < 1 or > 730)
        {
            throw new DomainException("booking_window_days must be between 1 and 730.");
        }

        if (!TimeOnly.TryParseExact(checkInTime?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedCheckIn))
        {
            throw new DomainException("check_in_time must be in HH:mm 24-hour format.");
        }

        if (!TimeOnly.TryParseExact(checkOutTime?.Trim(), "HH:mm", CultureInfo.InvariantCulture, DateTimeStyles.None, out var parsedCheckOut))
        {
            throw new DomainException("check_out_time must be in HH:mm 24-hour format.");
        }

        var entity = existing ?? new ListingBookingSettings(listingId, now);
        entity.MinNights = minNights;
        entity.MaxNights = maxNights;
        entity.AdvanceNoticeDays = advanceNoticeDays;
        entity.BookingWindowDays = bookingWindowDays;
        entity.CheckInTime = parsedCheckIn;
        entity.CheckOutTime = parsedCheckOut;
        entity.InstantBook = instantBook;
        entity.UpdatedAt = now;
        return entity;
    }
}
