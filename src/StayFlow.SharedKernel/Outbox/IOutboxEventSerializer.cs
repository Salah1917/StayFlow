namespace StayFlow.SharedKernel.Outbox;

public interface IOutboxEventSerializer
{
    string Serialize(object domainEvent);

    object? Deserialize(string eventType, string payload);
}
