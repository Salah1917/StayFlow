using MediatR;

namespace StayFlow.SharedKernel.Events;

public sealed record ListingPublished(
    Guid ListingId,
    Guid HostId,
    string Title,
    string Slug,
    DateTimeOffset OccurredAt) : INotification;

public sealed record ListingUpdated(
    Guid ListingId,
    Guid HostId,
    string Title,
    string Slug,
    DateTimeOffset OccurredAt) : INotification;

public sealed record ListingUnpublished(
    Guid ListingId,
    Guid HostId,
    string? Reason,
    DateTimeOffset OccurredAt) : INotification;

public sealed record ListingPricingUpdated(
    Guid ListingId,
    long BasePrice,
    string Currency,
    DateTimeOffset OccurredAt) : INotification;

public sealed record ListingBookingSettingsUpdated(
    Guid ListingId,
    bool InstantBook,
    DateTimeOffset OccurredAt) : INotification;
