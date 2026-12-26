using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Analytics.Domain;

public sealed class DailyBookingMetric : Entity<Guid>
{
    private DailyBookingMetric()
    {
        City = string.Empty;
        Currency = "USD";
    }

    private DailyBookingMetric(
        Guid id,
        DateOnly date,
        Guid listingId,
        Guid hostId,
        string city,
        string currency,
        DateTimeOffset updatedAt)
        : base(id)
    {
        Date = date;
        ListingId = listingId;
        HostId = hostId;
        City = city;
        Currency = currency;
        UpdatedAt = updatedAt;
    }

    public DateOnly Date { get; private set; }
    public Guid ListingId { get; private set; }
    public Guid HostId { get; private set; }
    public string City { get; private set; }
    public int ConfirmedCount { get; private set; }
    public int CancelledCount { get; private set; }
    public int CompletedCount { get; private set; }
    public int BookedNights { get; private set; }
    public long GrossRevenue { get; private set; }
    public long HostPayout { get; private set; }
    public long RefundsAmount { get; private set; }
    public string Currency { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static DailyBookingMetric Create(
        DateOnly date,
        Guid listingId,
        Guid hostId,
        string city,
        string currency,
        DateTimeOffset now) =>
        new(Guid.NewGuid(), date, listingId, hostId, city, currency, now);

    public void RecordConfirmed(int nights, long grossAmount, DateTimeOffset now)
    {
        ConfirmedCount++;
        BookedNights += Math.Max(0, nights);
        GrossRevenue += Math.Max(0, grossAmount);
        UpdatedAt = now;
    }

    public void RecordCancelled(int nightsToRelease, long refundAmount, DateTimeOffset now)
    {
        CancelledCount++;
        BookedNights = Math.Max(0, BookedNights - Math.Max(0, nightsToRelease));
        RefundsAmount += Math.Max(0, refundAmount);
        UpdatedAt = now;
    }

    public void RecordCompleted(DateTimeOffset now)
    {
        CompletedCount++;
        UpdatedAt = now;
    }

    public void RecordEscrowReleased(long hostPayoutAmount, DateTimeOffset now)
    {
        HostPayout += Math.Max(0, hostPayoutAmount);
        UpdatedAt = now;
    }
}

public sealed class ListingAnalyticsMetric : Entity<Guid>
{
    private ListingAnalyticsMetric()
    {
        Title = string.Empty;
        City = string.Empty;
        Currency = "USD";
    }

    private ListingAnalyticsMetric(
        Guid listingId,
        Guid hostId,
        string title,
        string city,
        bool isActive,
        string currency,
        DateTimeOffset now)
        : base(listingId)
    {
        HostId = hostId;
        Title = title;
        City = city;
        IsActive = isActive;
        Currency = currency;
        UpdatedAt = now;
    }

    public Guid ListingId => Id;
    public Guid HostId { get; private set; }
    public string Title { get; private set; }
    public string City { get; private set; }
    public bool IsActive { get; private set; }
    public int ConfirmedBookings { get; private set; }
    public int CancelledBookings { get; private set; }
    public int CompletedBookings { get; private set; }
    public int BookedNights { get; private set; }
    public long GrossRevenue { get; private set; }
    public long HostPayout { get; private set; }
    public long RefundsAmount { get; private set; }
    public string Currency { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }

    public static ListingAnalyticsMetric Create(
        Guid listingId,
        Guid hostId,
        string title,
        string city,
        bool isActive,
        string currency,
        DateTimeOffset now) =>
        new(listingId, hostId, title, city, isActive, currency, now);

    public void SetActive(bool isActive, string? title, string? city, DateTimeOffset now)
    {
        IsActive = isActive;
        if (!string.IsNullOrWhiteSpace(title)) Title = title;
        if (!string.IsNullOrWhiteSpace(city)) City = city;
        UpdatedAt = now;
    }

    public void RecordConfirmed(int nights, long grossAmount, DateTimeOffset now)
    {
        ConfirmedBookings++;
        BookedNights += Math.Max(0, nights);
        GrossRevenue += Math.Max(0, grossAmount);
        UpdatedAt = now;
    }

    public void RecordCancelled(int nightsToRelease, long refundAmount, DateTimeOffset now)
    {
        CancelledBookings++;
        BookedNights = Math.Max(0, BookedNights - Math.Max(0, nightsToRelease));
        RefundsAmount += Math.Max(0, refundAmount);
        UpdatedAt = now;
    }

    public void RecordCompleted(DateTimeOffset now)
    {
        CompletedBookings++;
        UpdatedAt = now;
    }

    public void RecordEscrowReleased(long hostPayoutAmount, DateTimeOffset now)
    {
        HostPayout += Math.Max(0, hostPayoutAmount);
        UpdatedAt = now;
    }
}

public sealed class BookingProjectionRecord : Entity<Guid>
{
    private BookingProjectionRecord()
    {
        Currency = "USD";
        City = string.Empty;
    }

    private BookingProjectionRecord(
        Guid bookingId,
        Guid listingId,
        Guid hostId,
        string city,
        DateOnly checkIn,
        DateOnly checkOut,
        long grossAmount,
        string currency,
        DateTimeOffset confirmedAt)
        : base(bookingId)
    {
        ListingId = listingId;
        HostId = hostId;
        City = city;
        CheckIn = checkIn;
        CheckOut = checkOut;
        GrossAmount = grossAmount;
        Currency = currency;
        ConfirmedAt = confirmedAt;
    }

    public Guid BookingId => Id;
    public Guid ListingId { get; private set; }
    public Guid HostId { get; private set; }
    public string City { get; private set; }
    public DateOnly CheckIn { get; private set; }
    public DateOnly CheckOut { get; private set; }
    public long GrossAmount { get; private set; }
    public string Currency { get; private set; }
    public bool IsCancelled { get; private set; }
    public bool IsCompleted { get; private set; }
    public bool EscrowReleasedRecorded { get; private set; }
    public DateTimeOffset ConfirmedAt { get; private set; }

    public int Nights => Math.Max(0, CheckOut.DayNumber - CheckIn.DayNumber);

    public static BookingProjectionRecord Create(
        Guid bookingId,
        Guid listingId,
        Guid hostId,
        string city,
        DateOnly checkIn,
        DateOnly checkOut,
        long grossAmount,
        string currency,
        DateTimeOffset confirmedAt) =>
        new(bookingId, listingId, hostId, city, checkIn, checkOut, grossAmount, currency, confirmedAt);

    public void MarkCancelled() => IsCancelled = true;
    public void MarkCompleted() => IsCompleted = true;
    public void MarkEscrowReleased() => EscrowReleasedRecorded = true;
}
