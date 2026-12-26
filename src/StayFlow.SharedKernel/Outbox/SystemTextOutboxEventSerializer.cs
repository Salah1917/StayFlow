using System.Text.Json;
using StayFlow.SharedKernel.Common;

namespace StayFlow.SharedKernel.Outbox;

/// <summary>
/// System.Text.Json serializer for outbox event payloads using snake_case naming.
/// </summary>
public sealed class SystemTextOutboxEventSerializer : IOutboxEventSerializer
{
    private static readonly JsonSerializerOptions SerializerOptions = new()
    {
        PropertyNamingPolicy = JsonNamingPolicy.SnakeCaseLower,
        DictionaryKeyPolicy = JsonNamingPolicy.SnakeCaseLower
    };

    public string Serialize(object domainEvent)
    {
        Guard.ThrowIfNull(domainEvent, nameof(domainEvent));
        return JsonSerializer.Serialize(domainEvent, domainEvent.GetType(), SerializerOptions);
    }

    public object? Deserialize(string eventType, string payload)
    {
        Guard.ThrowIfNullOrWhiteSpace(eventType, nameof(eventType));
        Guard.ThrowIfNullOrWhiteSpace(payload, nameof(payload));

        var resolvedType = ResolveType(eventType)
            ?? throw new InvalidOperationException($"Could not resolve outbox event type '{eventType}'.");

        return JsonSerializer.Deserialize(payload, resolvedType, SerializerOptions);
    }

    private static Type? ResolveType(string eventType)
    {
        var type = Type.GetType(eventType, throwOnError: false);
        if (type is not null)
        {
            return type;
        }

        foreach (var assembly in AppDomain.CurrentDomain.GetAssemblies())
        {
            type = assembly.GetType(eventType, throwOnError: false);
            if (type is not null)
            {
                return type;
            }
        }

        return null;
    }
}
