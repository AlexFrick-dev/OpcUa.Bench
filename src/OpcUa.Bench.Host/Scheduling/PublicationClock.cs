namespace OpcUa.Bench.Host.Scheduling;

/// <summary>Единая точка отсчёта для всех сигналов одной регистрации.</summary>
public sealed class PublicationClock(TimeProvider timeProvider)
{
    public DateTimeOffset StartedAt { get; } = timeProvider.GetUtcNow();
    private readonly long startTimestamp = timeProvider.GetTimestamp();

    public TimeSpan Elapsed => timeProvider.GetElapsedTime(startTimestamp);
}
