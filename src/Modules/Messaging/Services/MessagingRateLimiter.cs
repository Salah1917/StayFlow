using System.Collections.Concurrent;
using StayFlow.SharedKernel.Time;

namespace StayFlow.Modules.Messaging.Services;

public interface IMessagingRateLimiter
{
    bool TryAcquire(Guid userId);
}

/// <summary>
/// Sliding-window limiter enforcing max 20 chat messages per 10 seconds per user.
/// </summary>
public sealed class MessagingRateLimiter(IClock clock) : IMessagingRateLimiter
{
    public const int MaxMessages = 20;
    public static readonly TimeSpan Window = TimeSpan.FromSeconds(10);

    private readonly ConcurrentDictionary<Guid, Queue<DateTimeOffset>> _windows = new();

    public bool TryAcquire(Guid userId)
    {
        var now = clock.UtcNow;
        var queue = _windows.GetOrAdd(userId, _ => new Queue<DateTimeOffset>());

        lock (queue)
        {
            var cutoff = now.Subtract(Window);
            while (queue.Count > 0 && queue.Peek() <= cutoff)
            {
                queue.Dequeue();
            }

            if (queue.Count >= MaxMessages)
            {
                return false;
            }

            queue.Enqueue(now);
            return true;
        }
    }
}
