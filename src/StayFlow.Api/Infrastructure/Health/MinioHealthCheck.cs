using Microsoft.Extensions.Diagnostics.HealthChecks;
using Microsoft.Extensions.Options;

namespace StayFlow.Api.Infrastructure.Health;

/// <summary>
/// Checks MinIO liveness via its standard <c>/minio/health/live</c> endpoint.
/// </summary>
public sealed class MinioHealthCheck : IHealthCheck
{
    private readonly IHttpClientFactory _httpClientFactory;
    private readonly IOptions<MinioOptions> _options;

    public MinioHealthCheck(IHttpClientFactory httpClientFactory, IOptions<MinioOptions> options)
    {
        _httpClientFactory = httpClientFactory;
        _options = options;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        var endpoint = _options.Value.Endpoint;
        if (string.IsNullOrWhiteSpace(endpoint))
        {
            return HealthCheckResult.Unhealthy("MinIO endpoint is not configured.");
        }

        var normalizedBase = endpoint.StartsWith("http://", StringComparison.OrdinalIgnoreCase)
            || endpoint.StartsWith("https://", StringComparison.OrdinalIgnoreCase)
            ? endpoint.TrimEnd('/')
            : $"{(_options.Value.UseSsl ? "https" : "http")}://{endpoint.TrimEnd('/')}";

        try
        {
            var client = _httpClientFactory.CreateClient("minio-health");
            client.Timeout = TimeSpan.FromSeconds(3);
            using var response = await client.GetAsync($"{normalizedBase}/minio/health/live", cancellationToken);

            return response.IsSuccessStatusCode
                ? HealthCheckResult.Healthy($"MinIO reachable at {normalizedBase}.")
                : HealthCheckResult.Unhealthy($"MinIO returned HTTP {(int)response.StatusCode}.");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("MinIO health probe failed.", ex);
        }
    }
}
