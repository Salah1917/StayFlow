namespace StayFlow.SharedKernel.Messaging;

/// <summary>
/// Resolves or creates the conversation thread ID between a guest and host
/// for a booking (wired by Messaging in Phase 6).
/// </summary>
public interface IConversationThreadResolver
{
    Task<Guid?> GetThreadIdAsync(
        Guid listingId,
        Guid guestId,
        Guid hostId,
        CancellationToken cancellationToken = default);
}

public sealed class NullConversationThreadResolver : IConversationThreadResolver
{
    public Task<Guid?> GetThreadIdAsync(
        Guid listingId,
        Guid guestId,
        Guid hostId,
        CancellationToken cancellationToken = default) =>
        Task.FromResult<Guid?>(null);
}
