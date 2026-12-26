using MediatR;
using StayFlow.SharedKernel.Domain;

namespace StayFlow.Modules.Media.Domain;

public sealed record ImageUploaded(
    Guid ImageId,
    Guid OwnerId,
    ImageKind Kind,
    long SizeBytes,
    DateTimeOffset OccurredOn) : IDomainEvent, INotification;
