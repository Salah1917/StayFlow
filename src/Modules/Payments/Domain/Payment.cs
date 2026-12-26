using StayFlow.SharedKernel.Common;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Payments.Domain;

public sealed class Payment : AggregateRoot<Guid>
{
    public const int MaxPaymentIntentIdLength = 200;
    public const int MaxClientSecretLength = 300;
    public const int MaxFailureReasonLength = 500;

    private Payment()
    {
        Currency = Money.DefaultCurrency;
    }

    private Payment(
        Guid id,
        Guid bookingId,
        Guid guestId,
        Guid hostId,
        long grossAmount,
        long hostShareAmount,
        long platformFeeAmount,
        string currency,
        DateTimeOffset now)
        : base(id)
    {
        BookingId = bookingId;
        GuestId = guestId;
        HostId = hostId;
        GrossAmount = grossAmount;
        HostShareAmount = hostShareAmount;
        PlatformFeeAmount = platformFeeAmount;
        RefundedAmount = 0;
        Currency = currency;
        Status = PaymentStatus.Pending;
        CreatedAt = now;
        UpdatedAt = now;
    }

    public Guid BookingId { get; private set; }
    public Guid GuestId { get; private set; }
    public Guid HostId { get; private set; }
    public long GrossAmount { get; private set; }
    public long HostShareAmount { get; private set; }
    public long PlatformFeeAmount { get; private set; }
    public long RefundedAmount { get; private set; }
    public string Currency { get; private set; }
    public PaymentStatus Status { get; private set; }
    public string? PaymentIntentId { get; private set; }
    public string? ClientSecret { get; private set; }
    public DateTimeOffset? ReleaseAt { get; private set; }
    public DateTimeOffset? HeldAt { get; private set; }
    public DateTimeOffset? ReleasedAt { get; private set; }
    public DateTimeOffset? PaidOutAt { get; private set; }
    public DateTimeOffset? FailedAt { get; private set; }
    public string? FailureReason { get; private set; }
    public DateTimeOffset CreatedAt { get; private set; }
    public DateTimeOffset UpdatedAt { get; private set; }
    public byte[] RowVersion { get; private set; } = [];

    public static Result<Payment> CreatePending(
        Guid bookingId,
        Guid guestId,
        Guid hostId,
        long grossAmount,
        long hostShareAmount,
        long platformFeeAmount,
        string currency,
        DateTimeOffset now)
    {
        if (bookingId == Guid.Empty || guestId == Guid.Empty || hostId == Guid.Empty)
        {
            return Result<Payment>.Failure(new Error("ids_required", "Booking, guest, and host IDs are required.", ErrorType.Validation));
        }
        if (grossAmount <= 0 || hostShareAmount < 0 || platformFeeAmount < 0 || hostShareAmount + platformFeeAmount != grossAmount)
        {
            return Result<Payment>.Failure(new Error("invalid_amounts", "Gross amount must equal host share plus platform fee.", ErrorType.Validation));
        }

        var normalizedCurrency = Money.Of(grossAmount, currency).Currency;
        return Result<Payment>.Success(new Payment(
            Guid.NewGuid(),
            bookingId,
            guestId,
            hostId,
            grossAmount,
            hostShareAmount,
            platformFeeAmount,
            normalizedCurrency,
            now));
    }

    public Result SetPaymentIntent(string paymentIntentId, string clientSecret, DateTimeOffset now)
    {
        if (PaymentStateMachine.IsTerminal(Status))
        {
            return Result.Failure(new Error("payment_terminal", "Cannot set intent on a terminal payment.", ErrorType.Conflict));
        }
        if (string.IsNullOrWhiteSpace(paymentIntentId) || string.IsNullOrWhiteSpace(clientSecret))
        {
            return Result.Failure(new Error("intent_required", "PaymentIntentId and ClientSecret are required.", ErrorType.Validation));
        }

        PaymentIntentId = paymentIntentId.Trim();
        ClientSecret = clientSecret.Trim();
        UpdatedAt = now;
        return Result.Success();
    }

    public Result ApplyTransition(
        PaymentTrigger trigger,
        DateTimeOffset now,
        DateTimeOffset? releaseAt = null,
        long additionalRefundAmount = 0,
        string? failureReason = null)
    {
        var transition = PaymentStateMachine.Transition(Status, trigger);
        if (!transition.IsSuccess)
        {
            return Result.Failure(transition.Error!);
        }

        if (additionalRefundAmount < 0 || RefundedAmount + additionalRefundAmount > GrossAmount)
        {
            return Result.Failure(new Error(
                "refund_exceeds_gross",
                "Total refunded amount cannot exceed the original gross charge.",
                ErrorType.Validation));
        }

        var next = transition.Value;
        Status = next;
        UpdatedAt = now;

        switch (next)
        {
            case PaymentStatus.Held:
                HeldAt = now;
                break;
            case PaymentStatus.ReleaseScheduled:
                ReleaseAt = releaseAt ?? now.AddHours(24);
                break;
            case PaymentStatus.Released:
                ReleasedAt = now;
                break;
            case PaymentStatus.PaidOut:
                PaidOutAt = now;
                break;
            case PaymentStatus.PartiallyRefunded:
            case PaymentStatus.Refunded:
                RefundedAmount += additionalRefundAmount;
                break;
            case PaymentStatus.Failed:
                FailedAt = now;
                FailureReason = string.IsNullOrWhiteSpace(failureReason)
                    ? "payment_failed"
                    : failureReason.Trim()[..Math.Min(failureReason.Trim().Length, MaxFailureReasonLength)];
                break;
        }

        return Result.Success();
    }
}
