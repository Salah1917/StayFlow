using MediatR;

namespace StayFlow.SharedKernel.Events;

public sealed record BookingHeld(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    long TotalAmount,
    string Currency,
    DateTimeOffset HoldExpiresAt,
    DateTimeOffset OccurredAt) : INotification;

public sealed record BookingConfirmed(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    string ListingTitle,
    DateOnly CheckIn,
    DateOnly CheckOut,
    long TotalAmount,
    string Currency,
    string ConfirmationCode,
    DateTimeOffset OccurredAt) : INotification;

public sealed record BookingExpired(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    DateOnly CheckIn,
    DateOnly CheckOut,
    DateTimeOffset OccurredAt) : INotification;

public sealed record BookingCancelled(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    string CancelledByRole,
    long RefundAmount,
    string Currency,
    string? Reason,
    DateTimeOffset OccurredAt) : INotification;

public sealed record BookingCheckedIn(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    DateTimeOffset OccurredAt) : INotification;

public sealed record BookingCompleted(
    Guid BookingId,
    Guid ListingId,
    Guid GuestId,
    Guid HostId,
    DateTimeOffset OccurredAt) : INotification;
