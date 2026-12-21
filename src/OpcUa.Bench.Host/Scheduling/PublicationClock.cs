namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Единая точка отсчёта времени для планировщика.</summary>
public sealed class PublicationClock(TimeProvider timeProvider)
{
    public DateTimeOffset StartedAt { get; } = timeProvider.GetUtcNow();
    private readonly long startTimestamp = timeProvider.GetTimestamp();

    public TimeSpan Elapsed => timeProvider.GetElapsedTime(startTimestamp);

    public DateTimeOffset GetTimestamp(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        return StartedAt + elapsed;
    }
}
