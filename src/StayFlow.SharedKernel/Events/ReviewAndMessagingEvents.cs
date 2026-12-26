using MediatR;

namespace StayFlow.SharedKernel.Events;

public sealed record ReviewPublished(
    Guid ReviewId,
    Guid BookingId,
    Guid ListingId,
    Guid ReviewerId,
    Guid RevieweeId,
    int OverallRating,
    DateTimeOffset OccurredAt) : INotification;

public sealed record MessageSent(
    Guid MessageId,
    Guid ConversationId,
    Guid SenderId,
    Guid RecipientId,
    Guid ListingId,
    DateTimeOffset OccurredAt) : INotification;
