using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Booking.Domain;

public sealed class BookingStatusHistory : Entity<Guid>
{
    private BookingStatusHistory()
    {
        Actor = string.Empty;
    }

    private BookingStatusHistory(
        Guid id,
        Guid bookingId,
        BookingStatus fromStatus,
        BookingStatus toStatus,
        string? reason,
        string actor,
        DateTimeOffset occurredAt)
        : base(id)
    {
        BookingId = bookingId;
        FromStatus = fromStatus;
        ToStatus = toStatus;
        Reason = reason;
        Actor = actor;
        OccurredAt = occurredAt;
    }

    public Guid BookingId { get; private set; }
    public BookingStatus FromStatus { get; private set; }
    public BookingStatus ToStatus { get; private set; }
    public string? Reason { get; private set; }
    public string Actor { get; private set; }
    public DateTimeOffset OccurredAt { get; private set; }

    internal static BookingStatusHistory Record(
        Guid bookingId,
        BookingStatus fromStatus,
        BookingStatus toStatus,
        string? reason,
        string actor,
        DateTimeOffset occurredAt) =>
        new(Guid.NewGuid(), bookingId, fromStatus, toStatus, reason, actor, occurredAt);
}

public sealed class Booking : AggregateRoot<Guid>
{
    public const int MaxMessageLength = 2000;
    public static readonly TimeSpan InstantBookHoldDuration = TimeSpan.FromMinutes(15);
    public static readonly TimeSpan RequestToBookHoldDuration = TimeSpan.FromHours(24);
    public static readonly TimeSpan AcceptedPaymentWindow = TimeSpan.FromHours(24);

    private readonly List<BookingStatusHistory> _statusHistory = [];

    private Booking()
    {
        Currency = Money.DefaultCurrency;
        ConfirmationCode = string.Empty;
        CancellationPolicy = "moderate";
        CancellationPolicyText = string.Empty;
        ListingTimeZone = "UTC";
        NightlyBreakdownJson = "[]";
    }

    private Booking(
        Guid id,
        Guid listingId,
        Guid guestId,
        Guid hostId,
        DateOnly checkIn,
        DateOnly checkOut,
        int adults,
        int children,
        int infants,
        string? messageToHost,
        BookingStatus initialStatus,
        string confirmationCode,
        string currency,
        long accommodationSubtotal,
        long netAccommodation,
        long firstNightPrice,
        long cleaningFee,
        long guestServiceFee,
        long hostServiceFee,
        long totalAmount,
        string nightlyBreakdownJson,
        string cancellationPolicy,
        string cancellationPolicyText,
        string listingTimeZone,
        TimeOnly checkInTime,
        TimeOnly checkOutTime,
        DateTimeOffset holdExpiresAt,
        DateTimeOffset now)
        : base(id)
    {
        ListingId = listingId;
        GuestId = guestId;
        HostId = hostId;
        CheckIn = checkIn;
        CheckOut = checkOut;
        Adults = adults;
        Children = children;
        Infants = infants;
        MessageToHost = messageToHost;
        Status = initialStatus;
        ConfirmationCode = confirmationCode;
        Currency = currency;
        AccommodationSubtotal = accommodationSubtotal;
        NetAccommodation = netAccommodation;
        FirstNightPrice = firstNightPrice;
        CleaningFee = cleaningFee;
        GuestServiceFee = guestServiceFee;
        HostServiceFee = hostServiceFee;
        TotalAmount = totalAmount;
        NightlyBreakdownJson = nightlyBreakdownJson;
        CancellationPolicy = cancellationPolicy;
        CancellationPolicyVersion = 1;
        CancellationPolicyText = cancellationPolicyText;
        ListingTimeZone = listingTimeZone;
        CheckInTime = checkInTime;
        CheckOutTime = checkOutTime;
        HoldExpiresAt = holdExpiresAt;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid ListingId { get; private set; }
    public Guid GuestId { get; private set; }
    public Guid HostId { get; private set; }
    public DateOnly CheckIn { get; private set; }
    public DateOnly CheckOut { get; private set; }
    public int Adults { get; private set; }
    public int Children { get; private set; }
    public int Infants { get; private set; }
    public string? MessageToHost { get; private set; }
    public BookingStatus Status { get; private set; }
    public string ConfirmationCode { get; private set; }

    public string Currency { get; private set; }
    public long AccommodationSubtotal { get; private set; }
    public long NetAccommodation { get; private set; }
    public long FirstNightPrice { get; private set; }
    public long CleaningFee { get; private set; }
    public long GuestServiceFee { get; private set; }
    public long HostServiceFee { get; private set; }
    public long TotalAmount { get; private set; }
    public string NightlyBreakdownJson { get; private set; }

    public string CancellationPolicy { get; private set; }
    public int CancellationPolicyVersion { get; private set; }
    public string CancellationPolicyText { get; private set; }
    public string ListingTimeZone { get; private set; }
    public TimeOnly CheckInTime { get; private set; }
    public TimeOnly CheckOutTime { get; private set; }

    public DateTimeOffset? HoldExpiresAt { get; private set; }
    public DateTimeOffset? ConfirmedAt { get; private set; }
    public DateTimeOffset? CheckedInAt { get; private set; }
    public DateTimeOffset? CompletedAt { get; private set; }
    public DateTimeOffset? CancelledAt { get; private set; }
    public string? CancelledBy { get; private set; }
    public string? CancellationReason { get; private set; }
    public long? RefundAmount { get; private set; }
    public bool HostPenaltyRecorded { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public uint RowVersion { get; private set; }

    public IReadOnlyList<BookingStatusHistory> StatusHistory => _statusHistory.AsReadOnly();

    public long HostPayoutEstimate => Math.Max(0, NetAccommodation + CleaningFee - HostServiceFee);

    public long DiscountAmount => Math.Max(0, AccommodationSubtotal - NetAccommodation);

    public static Booking Create(
        Guid listingId,
        Guid guestId,
        Guid hostId,
        DateOnly checkIn,
        DateOnly checkOut,
        int adults,
        int children,
        int infants,
        string? messageToHost,
        bool instantBook,
        PricingQuoteResult quote,
        long hostServiceFee,
        string nightlyBreakdownJson,
        string cancellationPolicy,
        string cancellationPolicyText,
        string listingTimeZone,
        TimeOnly checkInTime,
        TimeOnly checkOutTime,
        DateTimeOffset now)
    {
        if (listingId == Guid.Empty || guestId == Guid.Empty || hostId == Guid.Empty)
        {
            throw new DomainException("Listing, guest, and host IDs are required.");
        }
        if (guestId == hostId)
        {
            throw new DomainException("Host cannot book their own listing.");
        }
        if (checkIn >= checkOut)
        {
            throw new DomainException("check_in must be before check_out.");
        }
        if (adults < 1 || children < 0 || infants < 0)
        {
            throw new DomainException("At least 1 adult is required and guest counts cannot be negative.");
        }

        var trimmedMsg = string.IsNullOrWhiteSpace(messageToHost) ? null : messageToHost.Trim();
        if (trimmedMsg is { Length: > MaxMessageLength })
        {
            throw new DomainException($"message_to_host cannot exceed {MaxMessageLength} characters.");
        }

        var initialStatus = instantBook ? BookingStatus.PendingPayment : BookingStatus.Requested;
        var holdDuration = instantBook ? InstantBookHoldDuration : RequestToBookHoldDuration;
        var firstNight = quote.Nights.Count > 0 ? quote.Nights[0].PriceMinorUnits : 0L;

        return new Booking(
            Guid.NewGuid(),
            listingId,
            guestId,
            hostId,
            checkIn,
            checkOut,
            adults,
            children,
            infants,
            trimmedMsg,
            initialStatus,
            ConfirmationCodeGenerator.Generate(),
            quote.Total.Currency,
            quote.AccommodationSubtotal.Amount,
            quote.NetAccommodation.Amount,
            firstNight,
            quote.CleaningFee.Amount,
            quote.GuestServiceFee.Amount,
            hostServiceFee,
            quote.Total.Amount,
            nightlyBreakdownJson,
            cancellationPolicy,
            cancellationPolicyText,
            listingTimeZone,
            checkInTime,
            checkOutTime,
            now.Add(holdDuration),
            now);
    }

    public Result ApplyTransition(
        BookingTrigger trigger,
        string actor,
        string? reason,
        DateTimeOffset now,
        long? refundAmount = null)
    {
        var result = BookingStateMachine.Transition(Status, trigger);
        if (!result.IsSuccess)
        {
            return Result.Failure(result.Error!);
        }

        var previous = Status;
        var next = result.Value;
        Status = next;
        UpdatedAt = now;

        switch (next)
        {
            case BookingStatus.PendingPayment:
                HoldExpiresAt = now.Add(AcceptedPaymentWindow);
                break;
            case BookingStatus.Confirmed:
                ConfirmedAt = now;
                HoldExpiresAt = null;
                break;
            case BookingStatus.InStay:
                CheckedInAt = now;
                break;
            case BookingStatus.Completed:
                CompletedAt = now;
                break;
            case BookingStatus.CancelledByGuest:
                CancelledAt = now;
                CancelledBy = "guest";
                CancellationReason = reason;
                RefundAmount = refundAmount ?? 0L;
                HoldExpiresAt = null;
                break;
            case BookingStatus.CancelledByHost:
                CancelledAt = now;
                CancelledBy = "host";
                CancellationReason = reason;
                RefundAmount = refundAmount ?? TotalAmount;
                HostPenaltyRecorded = previous == BookingStatus.Confirmed;
                HoldExpiresAt = null;
                break;
            case BookingStatus.Expired:
            case BookingStatus.Declined:
                HoldExpiresAt = null;
                break;
        }

        _statusHistory.Add(BookingStatusHistory.Record(Id, previous, next, reason, actor, now));
        return Result.Success();
    }

    /// <summary>
    /// Used solely for the late-payment recovery case (Story 6.4): when an expired
    /// booking's dates are still free in the calendar, re-confirms it directly.
    /// </summary>
    public Result ConfirmFromExpiredAfterCalendarReacquired(string actor, DateTimeOffset now)
    {
        if (Status != BookingStatus.Expired)
        {
            return Result.Failure(new Error(
                "invalid_transition",
                $"Cannot re-confirm booking in '{BookingStateMachine.ToSnakeCase(Status)}' status.",
                ErrorType.Conflict));
        }

        var previous = Status;
        Status = BookingStatus.Confirmed;
        ConfirmedAt = now;
        HoldExpiresAt = null;
        UpdatedAt = now;

        _statusHistory.Add(BookingStatusHistory.Record(
            Id,
            previous,
            BookingStatus.Confirmed,
            "Late payment succeeded and dates were re-acquired",
            actor,
            now));
        return Result.Success();
    }

    public Result ExtendHold(TimeSpan extension, DateTimeOffset now)
    {
        if (Status != BookingStatus.PendingPayment)
        {
            return Result.Failure(new Error(
                "booking_not_pending_payment",
                "Only pending_payment bookings can extend their checkout hold.",
                ErrorType.Conflict));
        }

        if (HoldExpiresAt.HasValue && HoldExpiresAt.Value <= now)
        {
            return Result.Failure(new Error(
                "hold_expired",
                "The booking hold has already expired.",
                ErrorType.Conflict));
        }

        var candidate = now.Add(extension);
        if (!HoldExpiresAt.HasValue || candidate > HoldExpiresAt.Value)
        {
            HoldExpiresAt = candidate;
            UpdatedAt = now;
        }

        return Result.Success();
    }
}
