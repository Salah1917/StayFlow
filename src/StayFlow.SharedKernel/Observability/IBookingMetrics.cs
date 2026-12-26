namespace StayFlow.SharedKernel.Observability;

public interface IBookingMetrics
{
    void IncrementBookingConflict();

    void IncrementHoldsExpired(int count = 1);
}

public sealed class NullBookingMetrics : IBookingMetrics
{
    public void IncrementBookingConflict()
    {
    }

    public void IncrementHoldsExpired(int count = 1)
    {
    }
}
