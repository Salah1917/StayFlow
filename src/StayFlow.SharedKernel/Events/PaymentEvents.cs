using MediatR;

namespace StayFlow.SharedKernel.Events;

public sealed record PaymentSucceeded(
    Guid PaymentId,
    Guid BookingId,
    Guid GuestId,
    Guid HostId,
    long Amount,
    string Currency,
    DateTimeOffset OccurredAt) : INotification;

public sealed record PaymentRefunded(
    Guid PaymentId,
    Guid BookingId,
    Guid GuestId,
    long RefundAmount,
    string Currency,
    DateTimeOffset OccurredAt) : INotification;

public sealed record PaymentRefundRequested(
    Guid PaymentId,
    Guid BookingId,
    Guid GuestId,
    long RefundAmount,
    string Currency,
    string Reason,
    DateTimeOffset OccurredAt) : INotification;

public sealed record EscrowReleased(
    Guid PaymentId,
    Guid BookingId,
    Guid HostId,
    long HostPayoutAmount,
    string Currency,
    DateTimeOffset OccurredAt) : INotification;

public sealed record PayoutCompleted(
    Guid PayoutId,
    Guid HostId,
    long Amount,
    string Currency,
    string Reference,
    DateTimeOffset OccurredAt) : INotification;

public sealed record DisputeOpened(
    Guid DisputeId,
    Guid BookingId,
    Guid GuestId,
    Guid HostId,
    string Description,
    DateTimeOffset OccurredAt) : INotification;

public sealed record DisputeResolved(
    Guid DisputeId,
    Guid BookingId,
    Guid GuestId,
    Guid HostId,
    string Resolution,
    long RefundAmount,
    string Currency,
    DateTimeOffset OccurredAt) : INotification;
