namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Единая точка отсчёта времени для планировщика.</summary>
public sealed partial class PublicationClock
{
    private readonly TimeProvider timeProvider;
    private readonly DateTimeOffset startedAt;
    private readonly long startTimestamp;

    public partial TimeSpan Elapsed => timeProvider.GetElapsedTime(startTimestamp);

    public partial PublicationClock(TimeProvider timeProvider)
    {
        this.timeProvider = timeProvider;
        startedAt = timeProvider.GetUtcNow();
        startTimestamp = timeProvider.GetTimestamp();
    }

    public partial DateTimeOffset GetTimestamp(TimeSpan elapsed)
    {
        ArgumentOutOfRangeException.ThrowIfLessThan(elapsed, TimeSpan.Zero);
        return startedAt + elapsed;
    }

    public partial PublicationTimer CreateTimer(Action callback) => new(this, timeProvider, callback);
}
