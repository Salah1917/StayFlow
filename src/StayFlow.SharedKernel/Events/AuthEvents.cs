using MediatR;
using StayFlow.SharedKernel.Accounts;

namespace StayFlow.SharedKernel.Events;

public sealed record UserRegistered(
    Guid UserId,
    string Email,
    string FullName,
    string RequestedRole,
    DateTimeOffset OccurredAt) : INotification;

public sealed record HostActivated(
    Guid UserId,
    string Email,
    string FullName,
    DateTimeOffset OccurredAt) : INotification;

public sealed record UserStatusChanged(
    Guid UserId,
    AccountStatus PreviousStatus,
    AccountStatus NewStatus,
    string? Reason,
    Guid AdminUserId,
    DateTimeOffset OccurredAt) : INotification;

public sealed record UserVerificationApproved(
    Guid UserId,
    Guid VerificationId,
    DateTimeOffset OccurredAt) : INotification;
