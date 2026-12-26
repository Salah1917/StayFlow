using Microsoft.Extensions.Caching.Memory;
using StayFlow.Modules.Users.Contracts;

namespace StayFlow.Modules.Users.Services;

/// <summary>
/// Short-lived cache for <c>GET /api/users/me</c> (30 seconds per user).
/// Invalidated explicitly on profile, host profile, verification, payout, or status changes.
/// </summary>
public sealed class UserMeCache(IMemoryCache cache)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromSeconds(30);
    private static string Key(Guid userId) => $"users:me:{userId}";

    public bool TryGet(Guid userId, out UserProfileResponse response)
    {
        var cached = cache.Get<UserProfileResponse>(Key(userId));
        response = cached!;
        return cached is not null;
    }

    public void Set(Guid userId, UserProfileResponse response) =>
        cache.Set(Key(userId), response, Ttl);

    public void Remove(Guid userId) => cache.Remove(Key(userId));
}

/// <summary>
/// Short-lived cache for public host profiles (5 minutes). Invalidated
/// explicitly on profile edits, host activation, verification, and status changes.
/// </summary>
public sealed class HostProfileCache(IMemoryCache cache)
{
    private static readonly TimeSpan Ttl = TimeSpan.FromMinutes(5);
    private static string Key(Guid userId) => $"users:host:{userId}";

    public bool TryGet(Guid userId, out PublicHostProfileResponse response)
    {
        var cached = cache.Get<PublicHostProfileResponse>(Key(userId));
        response = cached!;
        return cached is not null;
    }

    public void Set(Guid userId, PublicHostProfileResponse response) =>
        cache.Set(Key(userId), response, Ttl);

    public void Remove(Guid userId) => cache.Remove(Key(userId));
}
