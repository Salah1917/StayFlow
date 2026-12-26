using Prometheus;

namespace StayFlow.Api.Infrastructure.Observability;

/// <summary>
/// Application-level Prometheus metrics exposed at <c>/metrics</c>.
/// </summary>
public static class StayFlowMetrics
{
    public static readonly Counter BookingConflictsTotal = Metrics.CreateCounter(
        "booking_conflicts_total",
        "Total number of booking conflicts caused by overlapping dates.");

    public static readonly Counter BookingHoldsExpiredTotal = Metrics.CreateCounter(
        "booking_holds_expired_total",
        "Total number of pending booking holds expired by the background job.");

    public static readonly Gauge EscrowReleaseLagSeconds = Metrics.CreateGauge(
        "escrow_release_lag_seconds",
        "Age in seconds of the oldest overdue escrow release.");

    public static readonly Gauge SignalRActiveConnections = Metrics.CreateGauge(
        "signalr_active_connections",
        "Current number of active SignalR connections.");

    public static readonly Histogram SearchQueryDurationSeconds = Metrics.CreateHistogram(
        "search_query_duration_seconds",
        "Duration of PostGIS spatial search queries in seconds.",
        new HistogramConfiguration
        {
            Buckets = Histogram.ExponentialBuckets(0.005, 2, 10)
        });
}
