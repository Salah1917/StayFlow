namespace StayFlow.SharedKernel.Outbox;

public sealed class OutboxOptions
{
    public const string SectionName = "Outbox";

    public int MaxRetries { get; set; } = OutboxMessage.DefaultMaxRetries;

    public int BatchSize { get; set; } = 50;
}
