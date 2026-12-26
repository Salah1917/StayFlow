using Npgsql;
using OpenTelemetry.Metrics;
using OpenTelemetry.Resources;
using OpenTelemetry.Trace;
using StayFlow.SharedKernel.Outbox;

namespace StayFlow.Api.Infrastructure.Observability;

public static class OpenTelemetryExtensions
{
    public static IServiceCollection AddStayFlowOpenTelemetry(
        this IServiceCollection services,
        IConfiguration configuration,
        bool hasRedisConnection)
    {
        var options = configuration.GetSection(ObservabilityOptions.SectionName).Get<ObservabilityOptions>()
            ?? new ObservabilityOptions();

        services.Configure<ObservabilityOptions>(configuration.GetSection(ObservabilityOptions.SectionName));

        services.AddOpenTelemetry()
            .ConfigureResource(resource => resource.AddService(
                serviceName: string.IsNullOrWhiteSpace(options.ServiceName) ? "StayFlow.Api" : options.ServiceName))
            .WithTracing(tracing =>
            {
                tracing
                    .AddSource(OutboxProcessor.ActivitySource.Name)
                    .AddSource(TracingMediatRBehavior<object, object>.ActivitySource.Name)
                    .AddSource("StayFlow.*")
                    .AddAspNetCoreInstrumentation(aspNet =>
                    {
                        aspNet.RecordException = true;
                        aspNet.Filter = ctx =>
                            !ctx.Request.Path.StartsWithSegments("/health")
                            && !ctx.Request.Path.StartsWithSegments("/ready")
                            && !ctx.Request.Path.StartsWithSegments("/metrics");
                    })
                    .AddHttpClientInstrumentation()
                    .AddEntityFrameworkCoreInstrumentation()
                    .AddNpgsql()
                    .AddSqlClientInstrumentation()
                    .AddHangfireInstrumentation();

                if (hasRedisConnection)
                {
                    tracing.AddRedisInstrumentation();
                }

                if (!string.IsNullOrWhiteSpace(options.OtlpEndpoint))
                {
                    tracing.AddOtlpExporter(otlp => otlp.Endpoint = new Uri(options.OtlpEndpoint));
                }
                else if (options.EnableConsoleExporter)
                {
                    tracing.AddConsoleExporter();
                }
            })
            .WithMetrics(metrics =>
            {
                metrics
                    .AddAspNetCoreInstrumentation()
                    .AddHttpClientInstrumentation()
                    .AddRuntimeInstrumentation()
                    .AddMeter("StayFlow.*");

                if (!string.IsNullOrWhiteSpace(options.OtlpEndpoint))
                {
                    metrics.AddOtlpExporter(otlp => otlp.Endpoint = new Uri(options.OtlpEndpoint));
                }
            });

        return services;
    }
}
