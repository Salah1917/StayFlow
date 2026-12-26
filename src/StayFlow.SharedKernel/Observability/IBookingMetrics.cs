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

public interface ISearchMetrics
{
    void RecordSearchDuration(double seconds);
}

public sealed class NullSearchMetrics : ISearchMetrics
{
    public void RecordSearchDuration(double seconds)
    {
    }
}

public interface ISignalRMetrics
{
    void ConnectionOpened();
    void ConnectionClosed();
}

public sealed class NullSignalRMetrics : ISignalRMetrics
{
    public void ConnectionOpened() { }
    public void ConnectionClosed() { }
}
