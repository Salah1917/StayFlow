using Microsoft.Extensions.Diagnostics.HealthChecks;
using Npgsql;

namespace StayFlow.Api.Infrastructure.Health;

/// <summary>
/// Verifies PostgreSQL connectivity and that the PostGIS extension is available.
/// </summary>
public sealed class PostGisHealthCheck : IHealthCheck
{
    private readonly string _connectionString;

    public PostGisHealthCheck(string connectionString)
    {
        _connectionString = connectionString;
    }

    public async Task<HealthCheckResult> CheckHealthAsync(
        HealthCheckContext context,
        CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(_connectionString))
        {
            return HealthCheckResult.Unhealthy("PostgreSQL connection string is not configured.");
        }

        try
        {
            await using var conn = new NpgsqlConnection(_connectionString);
            await conn.OpenAsync(cancellationToken);

            await using var cmd = new NpgsqlCommand("SELECT PostGIS_Version()", conn);
            var version = await cmd.ExecuteScalarAsync(cancellationToken) as string;

            return string.IsNullOrWhiteSpace(version)
                ? HealthCheckResult.Degraded("PostgreSQL connected, but PostGIS extension version could not be read.")
                : HealthCheckResult.Healthy($"PostGIS {version}");
        }
        catch (Exception ex) when (ex is not OperationCanceledException)
        {
            return HealthCheckResult.Unhealthy("PostgreSQL/PostGIS readiness check failed.", ex);
        }
    }
}
