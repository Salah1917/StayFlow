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

public interface IEscrowMetrics
{
    void SetEscrowReleaseLagSeconds(double lagSeconds);
}

public sealed class NullEscrowMetrics : IEscrowMetrics
{
    public void SetEscrowReleaseLagSeconds(double lagSeconds)
    {
    }
}
