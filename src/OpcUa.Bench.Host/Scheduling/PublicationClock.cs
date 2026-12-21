namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Единая точка отсчёта времени для планировщика.</summary>
public sealed class PublicationClock(TimeProvider timeProvider)
{
    private readonly DateTimeOffset startedAt = timeProvider.GetUtcNow();
    private readonly long startTimestamp = timeProvider.GetTimestamp();

    public TimeSpan Elapsed => timeProvider.GetElapsedTime(startTimestamp);

    public DateTimeOffset GetTimestamp(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        return startedAt + elapsed;
    }

    public PublicationTimer CreateTimer(Action callback) => throw new NotImplementedException();
}
