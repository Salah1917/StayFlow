using StayFlow.SharedKernel.Common;

namespace StayFlow.Modules.Booking.Domain;

public enum BookingStatus
{
    Requested,
    PendingPayment,
    Confirmed,
    InStay,
    Completed,
    Expired,
    Declined,
    CancelledByGuest,
    CancelledByHost
}

public enum BookingTrigger
{
    HostAccept,
    HostDecline,
    PaymentSucceeded,
    HoldExpired,
    GuestCancel,
    HostCancel,
    CheckInReached,
    CheckOutReached
}

/// <summary>
/// Single authoritative state machine for <see cref="Booking"/> lifecycle transitions.
/// </summary>
public static class BookingStateMachine
{
    public static bool IsTerminal(BookingStatus status) =>
        status is BookingStatus.Completed
            or BookingStatus.Expired
            or BookingStatus.Declined
            or BookingStatus.CancelledByGuest
            or BookingStatus.CancelledByHost;

    public static Result<BookingStatus> Transition(BookingStatus current, BookingTrigger trigger)
    {
        if (IsTerminal(current))
        {
            return Result<BookingStatus>.Failure(new Error(
                "invalid_transition",
                $"Booking is in terminal state '{ToSnakeCase(current)}' and cannot handle '{trigger}'.",
                ErrorType.Conflict));
        }

        BookingStatus? next = (current, trigger) switch
        {
            (BookingStatus.Requested, BookingTrigger.HostAccept) => BookingStatus.PendingPayment,
            (BookingStatus.Requested, BookingTrigger.HostDecline) => BookingStatus.Declined,
            (BookingStatus.Requested, BookingTrigger.HoldExpired) => BookingStatus.Expired,

            (BookingStatus.PendingPayment, BookingTrigger.PaymentSucceeded) => BookingStatus.Confirmed,
            (BookingStatus.PendingPayment, BookingTrigger.HoldExpired) => BookingStatus.Expired,
            (BookingStatus.PendingPayment, BookingTrigger.GuestCancel) => BookingStatus.CancelledByGuest,

            (BookingStatus.Confirmed, BookingTrigger.GuestCancel) => BookingStatus.CancelledByGuest,
            (BookingStatus.Confirmed, BookingTrigger.HostCancel) => BookingStatus.CancelledByHost,
            (BookingStatus.Confirmed, BookingTrigger.CheckInReached) => BookingStatus.InStay,

            (BookingStatus.InStay, BookingTrigger.CheckOutReached) => BookingStatus.Completed,

            _ => null
        };

        return next.HasValue
            ? Result<BookingStatus>.Success(next.Value)
            : Result<BookingStatus>.Failure(new Error(
                "invalid_transition",
                $"Cannot transition booking from '{ToSnakeCase(current)}' on '{trigger}'.",
                ErrorType.Conflict));
    }

    public static string ToSnakeCase(BookingStatus status) => status switch
    {
        BookingStatus.Requested => "requested",
        BookingStatus.PendingPayment => "pending_payment",
        BookingStatus.Confirmed => "confirmed",
        BookingStatus.InStay => "in_stay",
        BookingStatus.Completed => "completed",
        BookingStatus.Expired => "expired",
        BookingStatus.Declined => "declined",
        BookingStatus.CancelledByGuest => "cancelled_by_guest",
        BookingStatus.CancelledByHost => "cancelled_by_host",
        _ => "unknown"
    };
}
