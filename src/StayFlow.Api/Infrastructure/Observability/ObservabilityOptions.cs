namespace StayFlow.Api.Infrastructure.Observability;

public sealed class ObservabilityOptions
{
    public const string SectionName = "OpenTelemetry";

    public string ServiceName { get; set; } = "StayFlow.Api";

    public string? OtlpEndpoint { get; set; }

    public bool EnableConsoleExporter { get; set; }
}
