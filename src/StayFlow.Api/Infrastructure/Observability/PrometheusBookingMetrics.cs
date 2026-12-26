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
