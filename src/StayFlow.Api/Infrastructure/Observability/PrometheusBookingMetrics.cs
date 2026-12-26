using StayFlow.SharedKernel.Observability;

namespace StayFlow.Api.Infrastructure.Observability;

public sealed class PrometheusBookingMetrics : IBookingMetrics
{
    public void IncrementBookingConflict() => StayFlowMetrics.BookingConflictsTotal.Inc();

    public void IncrementHoldsExpired(int count = 1)
    {
        if (count > 0)
        {
            StayFlowMetrics.BookingHoldsExpiredTotal.Inc(count);
        }
    }
}

public sealed class PrometheusEscrowMetrics : IEscrowMetrics
{
    public void SetEscrowReleaseLagSeconds(double lagSeconds) =>
        StayFlowMetrics.EscrowReleaseLagSeconds.Set(Math.Max(0, lagSeconds));
}

public sealed class PrometheusSearchMetrics : ISearchMetrics
{
    public void RecordSearchDuration(double seconds) =>
        StayFlowMetrics.SearchQueryDurationSeconds.Observe(Math.Max(0, seconds));
}

public sealed class PrometheusSignalRMetrics : ISignalRMetrics
{
    public void ConnectionOpened() => StayFlowMetrics.SignalRActiveConnections.Inc();

    public void ConnectionClosed() => StayFlowMetrics.SignalRActiveConnections.Dec();
}
