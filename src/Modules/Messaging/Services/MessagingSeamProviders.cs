using Microsoft.EntityFrameworkCore;
using StayFlow.Modules.Messaging.Data;
using StayFlow.SharedKernel.Listings;
using StayFlow.SharedKernel.Messaging;
using StayFlow.SharedKernel.Users;

namespace StayFlow.Modules.Messaging.Services;

public sealed class MessagingHostResponseStatsProvider(IMessagingApi messaging) : IHostResponseStatsProvider
{
    public async Task<decimal?> GetResponseRateAsync(Guid hostId, CancellationToken cancellationToken = default)
    {
        var stats = await messaging.GetHostResponseStatsAsync(hostId, cancellationToken);
        return stats.ResponseRatePercent;
    }
}

public sealed class MessagingThreadResolver(MessagingDbContext db) : IConversationThreadResolver
{
    public async Task<Guid?> GetThreadIdAsync(
        Guid listingId,
        Guid guestId,
        Guid hostId,
        CancellationToken cancellationToken = default)
    {
        var id = await db.Conversations
            .AsNoTracking()
            .Where(c => c.ListingId == listingId && c.GuestId == guestId && c.HostId == hostId)
            .Select(c => (Guid?)c.Id)
            .FirstOrDefaultAsync(cancellationToken);

        return id;
    }
}

public sealed class NullMessagingBookingSeam : IMessagingBookingSeam
{
    public Task<string?> GetLatestBookingStatusAsync(Guid listingId, Guid guestId, CancellationToken cancellationToken = default) =>
        Task.FromResult<string?>(null);

    public Task<bool> HasConfirmedBookingAsync(Guid listingId, Guid guestId, CancellationToken cancellationToken = default) =>
        Task.FromResult(false);
}

public sealed class NullListingLookupForMessaging : IListingLookupProvider
{
    public Task<ListingLookupDto?> GetByIdAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingLookupDto?> GetBySlugAsync(string slug, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingLookupDto?>(null);

    public Task<ListingAccessDetailsDto?> GetAccessDetailsAsync(Guid listingId, CancellationToken cancellationToken = default) =>
        Task.FromResult<ListingAccessDetailsDto?>(null);
}
